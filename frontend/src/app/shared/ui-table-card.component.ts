import { ChangeDetectorRef, Component, EventEmitter, Input, OnChanges, OnDestroy, Output } from '@angular/core';
import { CommonModule } from '@angular/common';
import { Subscription } from 'rxjs';
import { I18nService } from '../i18n/i18n.service';
import { TranslatePipe } from '../i18n/translate.pipe';

export type TableAggregateOp = 'count'|'countDistinct'|'sum'|'avg'|'min'|'max';
export type TableAggregate = { op: TableAggregateOp; field: string; label: string };
export type TableConfig = {
  groupBy?: string[];            // group header fields (GROUP BY)
  aggregates?: TableAggregate[]; // calculated columns shown on each group header
  columns?: string[];            // detail columns (or the table columns when not grouped)
  filterFields?: string[];       // drop-down filters above the table
  sortField?: string; sortDir?: 'asc'|'desc';
  rowLimit?: number;             // visible rows when not grouped
  minCount?: number;             // HAVING on the first calculated column
  expand?: 'none'|'first'|'all'; // groups open at start
};
type Row = Record<string, unknown>;
type Group = { key: string; values: Row; rows: Row[]; aggs: Row };
type Sort = { field: string; dir: 'asc'|'desc' } | null;

const OP_LABEL: Record<TableAggregateOp,string> = { count:'Cantidad', countDistinct:'Distintos', sum:'Suma', avg:'Promedio', min:'Mínimo', max:'Máximo' };
export function aggregateName(a: TableAggregate) { return (a.label || '').trim() || (a.op === 'count' && !a.field ? OP_LABEL.count : `${OP_LABEL[a.op] || a.op} ${a.field || ''}`.trim()); }
// Display text of a calculated column: aggregateName() stays in Spanish because it is the key of the values and of the saved sort.
export function aggregateLabel(a: TableAggregate, t: (text: string) => string) { return (a.label || '').trim() || (a.op === 'count' && !a.field ? t(OP_LABEL.count) : `${OP_LABEL[a.op] ? t(OP_LABEL[a.op]) : a.op} ${a.field || ''}`.trim()); }
const empty = (v: unknown) => v === null || v === undefined || v === '';
function compare(a: unknown, b: unknown) {
  if (a === b) return 0; if (empty(a)) return 1; if (empty(b)) return -1;
  const na = Number(a), nb = Number(b);
  if (Number.isFinite(na) && Number.isFinite(nb)) return na - nb;
  return String(a).localeCompare(String(b), 'es', { numeric: true, sensitivity: 'base' });
}
function aggregate(a: TableAggregate, rows: Row[]): unknown {
  if (a.op === 'count') return a.field ? rows.filter(r => !empty(r[a.field])).length : rows.length;
  const values = rows.map(r => r[a.field]).filter(v => !empty(v));
  if (a.op === 'countDistinct') return new Set(values.map(String)).size;
  if (a.op === 'min' || a.op === 'max') { if (!values.length) return null; const s = [...values].sort(compare); return a.op === 'min' ? s[0] : s[s.length - 1]; }
  const nums = values.map(Number).filter(Number.isFinite);
  if (a.op === 'sum') return nums.reduce((s, n) => s + n, 0);
  return nums.length ? Math.round(nums.reduce((s, n) => s + n, 0) / nums.length * 100) / 100 : null;
}

// "Tabla" chart: plain or grouped (expandable detail), with drop-down filters, sortable headers, full-text viewer and CSV export.
@Component({
  selector: 'ui-table-card', imports: [CommonModule, TranslatePipe],
  template: `<article>
<div class="title"><span>{{title}}</span><span class="tools"><button type="button" *ngIf="grouped" (click)="expandAll(true)" [title]="'Abrir todos los grupos' | t" [attr.aria-label]="'Abrir todos los grupos' | t">⤢</button><button type="button" *ngIf="grouped" (click)="expandAll(false)" [title]="'Cerrar todos los grupos' | t" [attr.aria-label]="'Cerrar todos los grupos' | t">⤡</button><button type="button" (click)="exportCsv()" [disabled]="!filteredRows.length" [title]="'Exportar a Excel (CSV)' | t" [attr.aria-label]="'Exportar a Excel' | t">⤓ Excel</button><button type="button" *ngIf="configurable" (click)="configure.emit()" [attr.aria-label]="'Configurar tabla' | t">⚙</button></span></div>
<div class="filters" *ngIf="filterFields.length"><select *ngFor="let f of filterFields" (change)="setFilter(f, $any($event.target).value)" [attr.aria-label]="'Filtrar por {field}' | t:{field: f}"><option value="" [selected]="!filterValues[f]">{{ 'Todos: {field}' | t:{field: f} }}</option><option *ngFor="let v of options[f]" [value]="v" [selected]="filterValues[f] === v">{{v}}</option></select><button type="button" class="clear" (click)="clearFilters()" [disabled]="!hasFilters()">{{ 'Limpiar filtros' | t }}</button></div>
<p class="warn" *ngIf="!configurable && singleRowGroups">{{warnText()}}</p>
<small class="count">{{countText()}}</small>
<div class="scroll" *ngIf="rows.length; else noRows">
<table *ngIf="grouped" class="grouped"><thead><tr><th class="toggle"></th><th *ngFor="let f of groupBy" (click)="sortGroups(f)" [class.sorted]="groupSort?.field===f">{{f}} <i>{{arrow(groupSort, f)}}</i></th><th *ngFor="let a of aggregates" (click)="sortGroups(name(a))" [class.sorted]="groupSort?.field===name(a)">{{label(a)}} <i>{{arrow(groupSort, name(a))}}</i></th></tr></thead>
<tbody><ng-container *ngFor="let g of groups; let gi=index"><tr class="group-row" [class.open]="expanded.has(g.key)" (click)="toggle(g.key)"><td class="toggle">{{expanded.has(g.key) ? '▾' : '▸'}}</td><td *ngFor="let f of groupBy" [class.missing]="isEmpty(g.values[f])"><b>{{show(g.values[f])}}</b></td><td *ngFor="let a of aggregates; let ai=index" [class.missing]="isEmpty(g.aggs[name(a)])"><span [class.badge]="ai===0">{{show(g.aggs[name(a)])}}</span></td></tr>
<tr *ngIf="expanded.has(g.key)" class="detail-row"><td></td><td [attr.colspan]="groupBy.length + aggregates.length"><table class="detail"><thead><tr><th *ngFor="let c of detailColumns" (click)="sortDetail(c)" [class.sorted]="detailSort?.field===c">{{c}} <i>{{arrow(detailSort, c)}}</i></th></tr></thead><tbody><tr *ngFor="let r of sortDetailRows(g.rows)"><td *ngFor="let c of detailColumns" [class.missing]="isEmpty(r[c])"><ng-container *ngTemplateOutlet="cellTpl; context: {$implicit: r[c], column: c}"></ng-container></td></tr></tbody></table></td></tr></ng-container></tbody></table>
<table *ngIf="!grouped"><thead><tr><th *ngFor="let c of detailColumns" (click)="sortDetail(c)" [class.sorted]="detailSort?.field===c">{{c}} <i>{{arrow(detailSort, c)}}</i></th></tr></thead><tbody><tr *ngFor="let r of visibleRows"><td *ngFor="let c of detailColumns" [class.missing]="isEmpty(r[c])"><ng-container *ngTemplateOutlet="cellTpl; context: {$implicit: r[c], column: c}"></ng-container></td></tr></tbody></table>
<button type="button" class="more" *ngIf="!grouped && visibleRows.length < sortedRows.length" (click)="showMore()">{{ 'Mostrar más' | t }}</button>
</div>
<ng-template #noRows><p class="empty">{{ 'Sin filas para mostrar.' | t }}</p></ng-template>
<ng-template #cellTpl let-value let-column="column"><span class="cell" *ngIf="isLong(value); else plain"><code>{{show(value)}}</code><button type="button" class="zoom" (click)="openText(column, value); $event.stopPropagation()" [attr.aria-label]="'Ver {column} completo' | t:{column: column}">🔍</button></span><ng-template #plain>{{show(value)}}</ng-template></ng-template>
<div class="viewer" *ngIf="viewer" (click)="closeViewer()"><div class="viewer-box" (click)="$event.stopPropagation()" role="dialog" [attr.aria-label]="viewer.title"><div class="viewer-head"><b>{{viewer.title}}</b><button type="button" (click)="closeViewer()" [attr.aria-label]="'Cerrar' | t">✕</button></div><pre>{{viewer.text}}</pre></div></div>
</article>`,
  styles: [`:host{display:block;grid-column:1/-1;min-width:0}
article{isolation:isolate;background:var(--surface);padding:14px 16px;border:1px solid var(--border);border-radius:var(--radius);box-shadow:var(--shadow);font:14px var(--font);color:var(--text);display:flex;flex-direction:column;gap:8px}
.title{display:flex;justify-content:space-between;align-items:center;font-weight:bold}.tools{display:flex;gap:4px}.tools button{border:1px solid var(--border-strong);background:var(--surface);border-radius:4px;padding:3px 8px;cursor:pointer;font-size:12px;color:var(--brand-dark)}.tools button:disabled{opacity:.5;cursor:default}
.filters{display:flex;flex-wrap:wrap;gap:8px}.filters select{flex:1 1 170px;max-width:240px;padding:6px 8px;border:1px solid var(--border-strong);border-radius:4px;background:var(--surface);font-size:13px}.clear{border:1px solid var(--brand);color:var(--brand-dark);background:var(--surface);border-radius:4px;padding:5px 10px;font-weight:bold;cursor:pointer}.clear:disabled{opacity:.5;cursor:default}
.count{color:var(--muted)}.scroll{overflow:auto;max-height:560px;background:var(--surface);border:1px solid var(--border-strong);border-radius:var(--radius-sm)}
table{border-collapse:collapse;width:100%;font-size:12px}th{position:sticky;top:0;z-index:1;background:var(--table-head);color:var(--text);box-shadow:inset 0 -2px 0 var(--border-strong);text-align:left;font-weight:600;text-transform:uppercase;font-size:11px;letter-spacing:.02em;white-space:nowrap;cursor:pointer;user-select:none;padding:9px}
th i{font-style:normal;color:var(--muted)}th.sorted{color:var(--brand-dark)}td{padding:8px 9px;border-bottom:1px solid var(--border);max-width:320px;overflow:hidden;text-overflow:ellipsis;white-space:nowrap}
.toggle{width:22px;color:var(--brand-dark);font-size:14px}.group-row{background:var(--surface);cursor:pointer}.group-row.open{background:var(--brand-soft)}.group-row.open td:first-child{box-shadow:inset 3px 0 0 var(--brand)}.group-row:hover,.group-row.open:hover{background:color-mix(in srgb,var(--brand) 14%,var(--surface))}.group-row td{border-bottom:1px solid var(--border-strong);font-size:13px;color:var(--text)}
.detail-row>td{padding:8px 12px 14px 28px;background:var(--table-detail);box-shadow:inset 3px 0 0 var(--brand)}.detail{border:1px solid var(--border-strong);border-radius:var(--radius-sm);background:var(--surface)}.detail th{position:static;background:var(--surface-alt);color:var(--text-2);box-shadow:inset 0 -1px 0 var(--border);font-size:10px}.detail td{font-size:12px}
.missing{color:color-mix(in srgb,#8a9a9e var(--ink),#fff);font-style:italic}.badge{display:inline-block;min-width:22px;padding:1px 7px;border-radius:11px;background:var(--brand);color:#fff;font-weight:bold;text-align:center;font-style:normal}
.cell{display:flex;align-items:center;gap:6px}.cell code{overflow:hidden;text-overflow:ellipsis;font-size:11px;max-width:260px}.zoom{border:1px solid var(--brand);background:var(--surface);border-radius:4px;cursor:pointer;padding:1px 5px;font-size:11px}
.warn{margin:0;padding:7px 10px;border-left:3px solid #e0a100;background:var(--surface-alt);color:color-mix(in srgb,#6b5200 var(--ink),#fff);font-size:12px}
.more{margin:8px;border:1px solid var(--border-strong);background:var(--surface);border-radius:4px;padding:5px 12px;cursor:pointer}.empty{color:var(--muted);margin:6px 0}
.viewer{position:fixed;inset:0;background:rgba(0,0,0,.35);display:flex;align-items:center;justify-content:center;z-index:50}.viewer-box{background:var(--surface);border-radius:6px;width:min(860px,92vw);max-height:80vh;display:flex;flex-direction:column}.viewer-head{display:flex;justify-content:space-between;align-items:center;padding:12px 16px;border-bottom:1px solid var(--border)}.viewer-head button{border:0;background:none;font-size:16px;cursor:pointer}
.viewer pre{margin:0;padding:14px 16px;overflow:auto;white-space:pre-wrap;word-break:break-word;font-size:12px}`]
})
export class UiTableCardComponent implements OnChanges, OnDestroy {
  @Input() title = ''; @Input() rows: Row[] = []; @Input() config: TableConfig = {}; @Input() configurable = true;
  @Output() configure = new EventEmitter<void>();
  filterValues: Record<string,string> = {}; options: Record<string,string[]> = {};
  groupSort: Sort = null; detailSort: Sort = null; expanded = new Set<string>();
  filteredRows: Row[] = []; groups: Group[] = []; sortedRows: Row[] = []; visibleRows: Row[] = []; visibleCount = 20;
  viewer: { title: string; text: string } | null = null;
  singleRowGroups = false; uniqueGroupFields: string[] = [];
  private lastConfigKey = ''; private expandPending = false;
  // Derived from config and rows once per change (never as getters): the template iterates them on every render, and
  // handing *ngFor a new array or new objects each time makes Angular rebuild those rows over and over.
  groupBy: string[] = []; grouped = false; aggregates: TableAggregate[] = []; filterFields: string[] = []; detailColumns: string[] = [];
  private derive() {
    const fields = this.rows.length ? Object.keys(this.rows[0]) : [];
    this.groupBy = [...(this.config.groupBy || [])];
    this.grouped = this.groupBy.length > 0;
    this.aggregates = this.grouped ? (this.config.aggregates?.length ? this.config.aggregates.map(a => ({ ...a })) : [{ op: 'count', field: '', label: '' }]) : [];
    this.filterFields = (this.config.filterFields || []).filter(f => !fields.length || fields.includes(f));
    this.detailColumns = this.config.columns?.length ? [...this.config.columns] : fields.filter(f => !this.groupBy.includes(f)).slice(0, 8);
  }
  setFilter(field: string, value: string) { this.filterValues = { ...this.filterValues, [field]: value }; this.recompute(); this.render(); }
  ngOnChanges() {
    this.derive();
    // Sort, expansion and visible rows go back to the configured defaults only when the configuration changes, not on each refresh.
    const key = JSON.stringify(this.config);
    if (key !== this.lastConfigKey) {
      this.lastConfigKey = key;
      const sort: Sort = this.config.sortField ? { field: this.config.sortField, dir: this.config.sortDir || 'asc' } : null;
      this.groupSort = this.grouped ? sort : null; this.detailSort = this.grouped ? null : sort;
      this.visibleCount = Math.min(Math.max(Number(this.config.rowLimit) || 20, 1), 500);
      this.expanded.clear(); this.recompute(true);
    } else this.recompute();
  }
  recompute(applyExpandDefault = false) {
    for (const f of this.filterFields) { this.filterValues[f] ??= ''; this.options[f] = [...new Set(this.rows.map(r => r[f]).filter(v => !empty(v)).map(String))].sort((a, b) => compare(a, b)); }
    this.filteredRows = this.rows.filter(r => Object.entries(this.filterValues).every(([f, v]) => !v || String(r[f] ?? '') === v));
    if (this.grouped) {
      const map = new Map<string, Row[]>();
      for (const r of this.filteredRows) { const k = JSON.stringify(this.groupBy.map(f => r[f] ?? null)); (map.get(k) || map.set(k, []).get(k)!).push(r); }
      let groups: Group[] = [...map].map(([key, rows]) => ({ key, rows, values: Object.fromEntries(this.groupBy.map(f => [f, rows[0][f]])), aggs: Object.fromEntries(this.aggregates.map(a => [aggregateName(a), aggregate(a, rows)])) }));
      if (this.config.minCount) { const first = aggregateName(this.aggregates[0]); groups = groups.filter(g => Number(g.aggs[first]) >= Number(this.config.minCount)); }
      const s = this.groupSort;
      if (s) groups.sort((x, y) => compare(s.field in x.values ? x.values[s.field] : x.aggs[s.field], s.field in y.values ? y.values[s.field] : y.aggs[s.field]) * (s.dir === 'desc' ? -1 : 1));
      this.groups = groups;
      // Editor hint: grouping by a field that is unique per row turns every row into its own group.
      this.singleRowGroups = groups.length > 1 && groups.every(g => g.rows.length === 1);
      this.uniqueGroupFields = this.singleRowGroups ? this.groupBy.filter(f => new Set(this.filteredRows.map(r => String(r[f] ?? ''))).size === this.filteredRows.length) : [];
      // The configured opening applies once there are groups: the table is often created before its data arrives.
      if (applyExpandDefault) this.expandPending = true;
      if (this.expandPending && groups.length) { this.expandPending = false; const mode = this.config.expand || 'first'; if (mode === 'all') groups.forEach(g => this.expanded.add(g.key)); else if (mode === 'first') this.expanded.add(groups[0].key); }
    } else {
      this.sortedRows = this.sortDetailRows(this.filteredRows);
      this.visibleRows = this.sortedRows.slice(0, this.visibleCount);
    }
  }
  sortDetailRows(rows: Row[]) { const s = this.detailSort; return s ? [...rows].sort((x, y) => compare(x[s.field], y[s.field]) * (s.dir === 'desc' ? -1 : 1)) : rows; }
  private nextSort(current: Sort, field: string): Sort { return current?.field !== field ? { field, dir: 'asc' } : current.dir === 'asc' ? { field, dir: 'desc' } : null; }
  sortGroups(field: string) { this.groupSort = this.nextSort(this.groupSort, field); this.recompute(); this.render(); }
  sortDetail(field: string) { this.detailSort = this.nextSort(this.detailSort, field); this.recompute(); this.render(); }
  arrow(sort: Sort, field: string) { return sort?.field === field ? (sort.dir === 'asc' ? '▲' : '▼') : '⇅'; }
  toggle(key: string) { this.expanded.has(key) ? this.expanded.delete(key) : this.expanded.add(key); this.render(); }
  expandAll(open: boolean) { this.expanded.clear(); if (open) this.groups.forEach(g => this.expanded.add(g.key)); this.render(); }
  showMore() { this.visibleCount += Math.max(Number(this.config.rowLimit) || 20, 20); this.recompute(); this.render(); }
  hasFilters() { return Object.values(this.filterValues).some(Boolean); }
  clearFilters() { this.filterValues = {}; this.recompute(); this.render(); }
  closeViewer() { this.viewer = null; this.render(); }
  // This app does not redraw after events on its own (the rest of the dashboard calls detectChanges too), so every action does it.
  private readonly langSub: Subscription;
  constructor(private cdr: ChangeDetectorRef, private i18n: I18nService) { this.langSub = i18n.changes.subscribe(() => this.render()); }
  ngOnDestroy() { this.langSub.unsubscribe(); }
  private render() { this.cdr.detectChanges(); }
  name(a: TableAggregate) { return aggregateName(a); }
  label(a: TableAggregate) { return aggregateLabel(a, text => this.i18n.t(text)); }
  countText() {
    const t = (text: string, params?: Record<string, unknown>) => this.i18n.t(text, params);
    if (this.grouped) return this.groups.length === 1 ? t('Mostrando {rows} filas en 1 grupo', { rows: this.i18n.num(this.filteredRows.length) }) : t('Mostrando {rows} filas en {groups} grupos', { rows: this.i18n.num(this.filteredRows.length), groups: this.i18n.num(this.groups.length) });
    if (this.visibleRows.length < this.sortedRows.length) return t('Mostrando {shown} de {total} filas', { shown: this.i18n.num(this.visibleRows.length), total: this.i18n.num(this.sortedRows.length) });
    return this.sortedRows.length === 1 ? t('1 fila') : t('{rows} filas', { rows: this.i18n.num(this.sortedRows.length) });
  }
  warnText() {
    return this.uniqueGroupFields.length
      ? this.i18n.t('Cada grupo tiene una sola fila: {fields} tiene un valor distinto en cada fila. Quitalo de "Agrupar por" y dejalo como columna del detalle.', { fields: this.uniqueGroupFields.join(', ') })
      : this.i18n.t('Cada grupo tiene una sola fila. Revisá los campos de "Agrupar por".');
  }
  isEmpty(v: unknown) { return empty(v); }
  // Dates arrive as ISO text (SQL and Mongo snapshots): shown in local time; the value itself is kept for sorting and export.
  show(v: unknown) {
    if (empty(v)) return this.i18n.t('No informado');
    if (typeof v === 'number') return this.i18n.num(v);
    const text = String(v);
    if (/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}/.test(text) && !Number.isNaN(Date.parse(text))) return this.i18n.date(text);
    return text;
  }
  isLong(v: unknown) { return typeof v === 'string' && v.length > 60; }
  openText(column: string, value: unknown) {
    let text = String(value ?? '');
    const brace = text.search(/[\[{]/);
    if (brace >= 0) { try { text = text.slice(0, brace) + JSON.stringify(JSON.parse(text.slice(brace)), null, 2); } catch {} }
    this.viewer = { title: column, text }; this.render();
  }
  exportCsv() {
    const columns = [...this.groupBy, ...this.detailColumns.filter(c => !this.groupBy.includes(c))];
    const esc = (v: unknown) => { const s = empty(v) ? '' : String(v); return /[";\n\r]/.test(s) ? `"${s.replace(/"/g, '""')}"` : s; };
    const rows = this.grouped ? this.groups.flatMap(g => this.sortDetailRows(g.rows)) : this.sortedRows;
    const csv = '﻿' + [columns.map(esc).join(';'), ...rows.map(r => columns.map(c => esc(r[c])).join(';'))].join('\r\n');
    const link = document.createElement('a');
    link.href = URL.createObjectURL(new Blob([csv], { type: 'text/csv;charset=utf-8' }));
    link.download = `${(this.title || this.i18n.t('tabla')).replace(/[\\/:*?"<>|]/g, '_')}.csv`;
    link.click(); setTimeout(() => URL.revokeObjectURL(link.href), 1000);
  }
}
