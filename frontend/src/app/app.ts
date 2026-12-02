import { ChangeDetectorRef, Component, OnDestroy, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { HttpClient } from '@angular/common/http';
import { forkJoin, interval, Subscription } from 'rxjs';
import { UiDialogComponent } from './shared/ui-dialog.component';
import { UiToastComponent } from './shared/ui-toast.component';
import { UiItemPickerComponent, PickerItem } from './shared/ui-item-picker.component';
import { UiMetricCardComponent, MetricGroup } from './shared/ui-metric-card.component';
import { UiTableCardComponent, aggregateName as tableAggregateName, aggregateLabel as tableAggregateLabel } from './shared/ui-table-card.component';
import { UiHelpComponent } from './shared/ui-help.component';
import { UiTourComponent, TourStep } from './shared/ui-tour.component';
import { newId } from './shared/new-id';
import { I18nService, Lang } from './i18n/i18n.service';
import { TranslatePipe } from './i18n/translate.pipe';

type Filter = { join: 'and'|'or'; field: string; type: 'auto'|'text'|'integer'|'decimal'|'date'|'datetime'|'boolean'; comparison: 'eq'|'ne'|'contains'|'notContains'|'like'|'notLike'|'exists'|'notExists'|'gt'|'gte'|'lt'|'lte'; value: string };
type AggregateOp = 'count'|'countDistinct'|'sum'|'avg'|'min'|'max';
type Aggregate = { op: AggregateOp; field: string; label: string };
// type 'table': rows with chosen columns, or GROUP BY groupBy with aggregates; filters act as WHERE, minCount as HAVING.
type Card = { id: string; title: string; type?: 'metric'|'table'; operation: 'count'|'sum'|'avg'; valueField: string; filterField: string; filterValue: string; groupField: string; minCount: number; filters?: Filter[];
  columns?: string[]; groupBy?: string[]; aggregates?: Aggregate[]; filterFields?: string[]; expand?: 'none'|'first'|'all'; sortField?: string; sortDir?: 'asc'|'desc'; rowLimit?: number };
type Source = 'sql'|'mongo'|'join';
// Each side of a combined report is an existing report or a query of its own (SQL or MongoDB).
type JoinSideKey = 'base'|'lookup';
type JoinSide = { kind: 'report'|'query'; reportId: number|null; source: 'sql'|'mongo'; query: string; sqlDatabase: string };
type JoinForm = { base: JoinSide; lookup: JoinSide; keys: {base:string;lookup:string}[]; type: 'left'|'inner'; columns: string[]; baseColumns: string[]; prefix: string; refresh: boolean };
function emptyJoinSide(): JoinSide { return { kind:'report', reportId:null, source:'sql', query:'', sqlDatabase:'' }; }
function emptyJoinForm(): JoinForm { return { base:emptyJoinSide(), lookup:emptyJoinSide(), keys:[{base:'',lookup:''}], type:'left', columns:[], baseColumns:[], prefix:'', refresh:true }; }
function joinSideFrom(raw:any, legacyReportId:any): JoinSide {
  if(raw&&typeof raw==='object')return { ...emptyJoinSide(), ...raw, reportId: raw.reportId??null, sqlDatabase: raw.sqlDatabase??'' };
  return { ...emptyJoinSide(), reportId: legacyReportId??null };
}
function joinFormFrom(query:string): JoinForm {
  const form=emptyJoinForm();
  try { const s=JSON.parse(query||'{}'); return { ...form, type:s.type==='inner'?'inner':'left', prefix:s.prefix||'', refresh:s.refresh!==false, base:joinSideFrom(s.base,s.baseReportId), lookup:joinSideFrom(s.lookup,s.lookupReportId), keys:Array.isArray(s.keys)&&s.keys.length?s.keys:form.keys, columns:Array.isArray(s.columns)?s.columns:[], baseColumns:Array.isArray(s.baseColumns)?s.baseColumns:[] }; }
  catch { return form; }
}
const joinSideReady=(s:JoinSide)=>s.kind==='report'?!!s.reportId:!!s.query.trim();
function joinQueryFrom(form:JoinForm): string {
  if(!joinSideReady(form.base)||!joinSideReady(form.lookup))return '';
  const side=(s:JoinSide)=>s.kind==='report'?{kind:'report',reportId:s.reportId}:{kind:'query',source:s.source,query:s.query,sqlDatabase:s.source==='sql'?s.sqlDatabase:''};
  return JSON.stringify({ base:side(form.base), lookup:side(form.lookup), keys:form.keys, type:form.type, columns:form.columns, baseColumns:form.baseColumns, prefix:form.prefix, refresh:form.refresh });
}
type Report = { id: number; name: string; source: Source; sqlDatabase?: string|null; query: string; cards: Card[]; refreshedAt: string|null; rowCount: number; queryDurationMs: number|null; totalDurationMs: number|null; schedule: string; scheduleError: string|null; nextRunAt: string|null };
type Page = { rows: Record<string,unknown>[]; page: number; pageSize: number; total: number };
type Summary = { id: string; title: string; values: {label:string;value:number}[]; type?: 'table'; columns?: string[]; rows?: Record<string,unknown>[]; total?: number };
type Board = { id:number; name:string; reports:{reportId:number;position:number;cards:Card[]}[] };
type MongoForm = { mode:'find'|'aggregate'; database:string; collection:string; filter:string; projection:string; sort:string; limit:number|null; pipeline:string };
function emptyMongoForm(): MongoForm { return { mode:'find', database:'', collection:'', filter:'', projection:'', sort:'', limit:null, pipeline:'' }; }
// Reads a stored Mongo query: parts may be shell-syntax text (current editor) or objects (older reports).
function mongoFormFrom(query:string): MongoForm {
  const form = emptyMongoForm();
  if(!query.trim())return form;
  let spec:any;
  try { spec=JSON.parse(query); } catch { form.filter=query; return form; }
  const text=(v:unknown)=>v===undefined||v===null?'':typeof v==='string'?v:JSON.stringify(v);
  form.database=String(spec.database??'');form.collection=String(spec.collection??'');
  if(spec.pipeline!==undefined){form.mode='aggregate';form.pipeline=text(spec.pipeline);}
  form.filter=text(spec.filter);form.projection=text(spec.projection);form.sort=text(spec.sort);
  form.limit=spec.limit?Number(spec.limit):null;
  return form;
}
function mongoQueryFrom(form:MongoForm): string {
  if(!form.collection.trim())return '';
  const spec:Record<string,unknown>={};
  if(form.database.trim())spec['database']=form.database.trim();
  spec['collection']=form.collection.trim();
  if(form.mode==='aggregate')spec['pipeline']=form.pipeline.trim()||'[]';
  else {
    if(form.filter.trim())spec['filter']=form.filter.trim();
    if(form.projection.trim())spec['projection']=form.projection.trim();
    if(form.sort.trim())spec['sort']=form.sort.trim();
    if(form.limit)spec['limit']=Number(form.limit);
  }
  return JSON.stringify(spec);
}
// White label: name, logos and colors come from the server (BRAND_* settings).
type Branding = { name: string; subtitle: string; title: string; logo: string; partnerLogo: string; favicon: string; color: string; navColor: string; tour: 'auto'|'manual'|'off' };
type Dialog = {kind:'name'|'confirm';title:string;message:string;value:string;acceptLabel:string;action:(value:string)=>void};

@Component({
  imports: [CommonModule, FormsModule, UiDialogComponent, UiToastComponent, UiItemPickerComponent, UiMetricCardComponent, UiTableCardComponent, UiHelpComponent, UiTourComponent, TranslatePipe],
  selector: 'app-root',
  styleUrl: './app.css',
  templateUrl: './app.html',
})
export class App implements OnInit, OnDestroy {
  reports: Report[] = [];
  boards: Board[] = [];
  board: Board|null = null;
  initialLoading = true;
  brand: Branding = { name: 'PulseDash', subtitle: 'Reportes e indicadores de tu operación', title: '', logo: '', partnerLogo: '', favicon: '', color: '', navColor: '', tour: 'auto' };
  customizing = false;
  summariesByReport: Record<number,Summary[]> = {};
  selected: Report|null = null;
  page: Page = {rows:[],page:1,pageSize:50,total:0};
  summaries: Summary[] = [];
  config: any = {};
  settingsOpen = false;
  editorMode: 'view'|'edit'|'create' = 'view';
  reportPickerOpen = false;
  dialog: Dialog|null = null;
  toast: {kind:'success'|'warning'|'error';message:string}|null = null;
  private toastTimer: ReturnType<typeof setTimeout>|null = null;
  previewOpen = true;
  previewToken = '';
  previewQuery = '';
  busy = false;
  refreshing = false;
  autoRefresh = false;
  executing = false;
  executionElapsedSeconds = 0;
  readonly scheduleOptions = ['off','2m','5m','10m','15m','30m','1h','2h','4h','cron'];
  cronExpression = '';
  private executionStartedAt = 0;
  private executionTimer: ReturnType<typeof setInterval>|null = null;
  private autoRefreshSubscription: Subscription|null = null;
  private polling = false;
  error = '';
  notice = '';
  private readonly langSubscription: Subscription;
  constructor(private http: HttpClient, private cdr: ChangeDetectorRef, readonly i18n: I18nService) {
    // Zoneless app: a language change only shows after an explicit redraw.
    this.langSubscription = i18n.changes.subscribe(() => this.cdr.detectChanges());
  }
  setLang(lang: string) { this.i18n.setLang(lang as Lang); }
  // Theme: 'auto' follows the operating system; 'light'/'dark' are forced through data-theme on <html> and remembered.
  theme: 'auto'|'light'|'dark' = (() => { try { const t = localStorage.getItem('pulsedash.theme'); return t === 'light' || t === 'dark' ? t : 'auto'; } catch { return 'auto'; } })();
  readonly themeLabels = { auto: 'Tema: automático', light: 'Tema: claro', dark: 'Tema: oscuro' } as const;
  applyTheme() {
    if (this.theme === 'auto') document.documentElement.removeAttribute('data-theme');
    else document.documentElement.setAttribute('data-theme', this.theme);
  }
  cycleTheme() {
    this.theme = this.theme === 'auto' ? 'light' : this.theme === 'light' ? 'dark' : 'auto';
    try { if (this.theme === 'auto') localStorage.removeItem('pulsedash.theme'); else localStorage.setItem('pulsedash.theme', this.theme); } catch { /* not remembered */ }
    this.applyTheme();
    this.cdr.detectChanges();
  }
  // Guided tours: one for the board, one for the report editor. Each starts by itself the first time and can be reopened
  // from its "Guía" button. Texts are Spanish keys translated by the dictionaries.
  tourOpen = false;
  tourSteps: TourStep[] = [];
  private tourKind: 'board'|'editor' = 'board';
  private tourWasCustomizing = false;
  private setCustomizing(value: boolean) { this.customizing = value; this.cdr.detectChanges(); }
  readonly boardTour: TourStep[] = [
    { title: 'Bienvenido a PulseDash', text: 'Este recorrido te muestra cómo leer el tablero y cómo armar tus propios reportes e indicadores. Podés salir cuando quieras y volver a verlo con el botón Guía.' },
    { selector: '.board-tabs', title: 'Tableros', text: 'Cada solapa es un tablero. Un tablero junta reportes de distintos orígenes, y el mismo reporte puede estar en varios tableros con indicadores distintos.' },
    { selector: '.report-section .heading', title: 'Reportes y fotos', text: 'Un reporte ejecuta una consulta sobre SQL Server, MongoDB o la combinación de ambos y guarda el resultado como una foto. Acá ves cuándo se tomó, cuántas filas tiene, de qué origen viene y cuánto tardó.' },
    { selector: '.report-section .heading button.primary', title: 'Actualizar la foto', text: 'Actualizar foto vuelve a ejecutar la consulta y reemplaza los datos. Ver muestra las filas y la configuración. Los reportes programados se actualizan solos.' },
    { selector: 'ui-metric-card', title: 'Indicadores', text: 'Un indicador resume la foto: cuenta, suma o promedia un campo, con filtros y agrupación. Las barras comparan los grupos entre sí.' },
    { selector: 'ui-table-card', title: 'Tablas agrupadas', text: 'La tabla agrupa filas como un GROUP BY y calcula totales por grupo. Filtrá con los desplegables, ordená con un clic en los encabezados, abrí un grupo para ver el detalle y exportá a Excel.' },
    { selector: '.add-card', title: 'Agregar un indicador', text: 'Creá un indicador nuevo sobre este reporte: elegís el tipo, el cálculo, los filtros y ves el resultado en vivo antes de guardarlo.' },
    { selector: '.header-actions .icon-btn', title: 'Refrescar y Automático', text: 'Refrescar trae las fotos más recientes sin consultar las bases. Automático lo repite cada cinco segundos mientras la pantalla está abierta.' },
    { selector: '.lang', title: 'Idioma y tema', text: 'Elegí español, inglés, portugués, francés o alemán. El botón de al lado alterna el tema automático, claro u oscuro.' },
    { selector: '[data-tour="customize"]', title: 'Personalizar', text: 'Personalizar activa el modo edición: agregás solapas y reportes, los reordenás, editás o quitás. En ese modo aparece una ayuda (?) junto a cada control.' },
    { selector: '.board-add', before: () => this.setCustomizing(true), title: 'Crear un reporte', text: 'Desde acá creás un reporte nuevo (SQL Server, MongoDB o combinado) o sumás uno que ya existe en otro tablero.' },
    { selector: '.edit-bar', before: () => this.setCustomizing(true), title: 'Modo edición', text: 'Renombrá o eliminá el tablero desde esta barra. Los cambios se guardan al momento; al terminar, usá Terminar edición.' },
    { before: () => this.setCustomizing(this.tourWasCustomizing), title: '¡Listo!', text: 'Para ver cómo se arma un reporte, abrí uno con Ver o Editar: el editor tiene su propia guía. Podés repetir este recorrido cuando quieras con el botón Guía.' },
  ];
  readonly editorTour: TourStep[] = [
    { selector: '.drawer-head', title: 'Editor de reportes', text: 'Acá se define qué consulta ejecuta el reporte, cada cuánto se actualiza y qué indicadores muestra.' },
    { selector: '[data-tour="source"]', title: 'Origen de datos', text: 'Elegí SQL Server, MongoDB o Combinado. Las consultas corren siempre con cuentas de solo lectura: el dashboard no puede modificar las bases.' },
    { selector: '.drawer .join-top | .drawer .mongo-query | .drawer-body > label > textarea', title: 'La consulta', text: 'SQL Server: un SELECT o un lote completo, incluso EXEC de un procedimiento. MongoDB: colección y filtro o pipeline, con la sintaxis de Compass. Combinado: dos lados y los campos que los unen, como un JOIN.' },
    { selector: '[data-tour="run"]', title: 'Probar la consulta', text: 'Ejecutá la consulta para ver las filas antes de guardar. En un reporte nuevo, Vista previa no guarda nada; en uno existente, Ejecutar actualiza la foto.' },
    { selector: '.drawer .schedule', title: 'Ejecución automática', text: 'Elegí si la foto se actualiza sola: cada pocos minutos, cada algunas horas o con una expresión cron.' },
    { selector: '[data-tour="cards"]', title: 'Indicadores del reporte', text: 'Agregá indicadores o tablas: elegí el cálculo, el campo, los filtros (Y/O) y la agrupación. Debajo de cada uno ves el resultado en vivo con los datos de la foto.' },
    { selector: '[data-tour="save"]', title: 'Guardar', text: 'Guardá para aplicar los cambios: el editor se cierra y el tablero se recarga con los indicadores nuevos.' },
  ];
  startTour(kind: 'board'|'editor' = 'board') {
    this.tourKind = kind;
    this.tourWasCustomizing = this.customizing;
    // Read-only view has no run or save buttons: those steps are left out.
    this.tourSteps = kind === 'board' ? this.boardTour
      : this.editorTour.filter(s => this.editorMode !== 'view' || !/data-tour="(run|save)"/.test(s.selector || ''));
    this.tourOpen = true;
    this.cdr.detectChanges();
  }
  closeTour() {
    this.tourOpen = false;
    if (this.tourKind === 'board') this.customizing = this.tourWasCustomizing;
    try { localStorage.setItem(`pulsedash.tour.${this.tourKind}`, 'done'); } catch { /* shown again next time */ }
    this.cdr.detectChanges();
  }
  private tourSeen(kind: 'board'|'editor') { try { return localStorage.getItem(`pulsedash.tour.${kind}`) === 'done'; } catch { return true; } }
  // Waits a moment so the branding (which carries the installation's tour mode) has arrived.
  private maybeStartTour(kind: 'board'|'editor') { if (!this.tourSeen(kind)) setTimeout(() => { if (this.brand.tour === 'auto' && !this.tourOpen && !this.tourSeen(kind)) this.startTour(kind); }, 800); }
  // A tab opened before a deploy keeps running the old bundle. Compare it with the server's bundle and reload when outdated:
  // right away if nothing is being edited, otherwise after warning once so unsaved changes are not lost.
  private readonly loadedBuild = document.querySelector('script[src*="main-"]')?.getAttribute('src')?.split('/').pop() || '';
  private versionTimer: ReturnType<typeof setInterval>|null = null;
  private updateNotified = false;
  private readonly onWindowFocus = () => this.checkVersion();
  checkVersion(beforeEditing=false) {
    if(!this.loadedBuild)return;
    // The published index.html (never cached) names the current bundle.
    this.http.get('/index.html',{responseType:'text',headers:{'Cache-Control':'no-cache'}}).subscribe({next:html=>{
      const build=/main-[\w-]+\.js/.exec(html)?.[0];
      if(!build||build===this.loadedBuild)return;
      if(!this.settingsOpen||beforeEditing){location.reload();return;}
      if(!this.updateNotified){this.updateNotified=true;this.notify('warning',this.i18n.t('Hay una versión nueva del dashboard: guardá los cambios y recargá la página (F5).'));}
    },error:()=>{}});
  }
  loadBranding() {
    this.http.get<Partial<Branding>>('/api/branding').subscribe({ next: b => {
      this.brand = { ...this.brand, ...b };
      document.title = this.brand.title || this.brand.name;
      const root = document.documentElement.style;
      if (this.brand.color) root.setProperty('--brand', this.brand.color);
      if (this.brand.navColor) root.setProperty('--nav', this.brand.navColor);
      if (this.brand.favicon) document.querySelector('link[rel=icon]')?.setAttribute('href', this.brand.favicon);
      this.cdr.detectChanges();
    }, error: () => {} });
  }
  ngOnInit() { this.applyTheme(); this.loadBranding(); this.initialize(); this.checkVersion(); window.addEventListener('focus',this.onWindowFocus); this.versionTimer=setInterval(()=>this.checkVersion(),60000); }
  initialize() {this.initialLoading=true;this.error='';forkJoin({config:this.http.get('/api/config'),reports:this.http.get<Report[]>('/api/reports'),boards:this.http.get<Board[]>('/api/boards')}).subscribe({next:data=>{this.config=data.config;this.reports=data.reports;this.boards=data.boards;this.board=data.boards.find(b=>b.id===this.board?.id)||data.boards[0]||null;this.initialLoading=false;this.cdr.detectChanges();this.loadBoardSummaries();if(this.boardReports().length)this.maybeStartTour('board');},error:e=>{this.initialLoading=false;this.fail(e);this.cdr.detectChanges()}});}
  ngOnDestroy() { this.langSubscription.unsubscribe(); window.removeEventListener('focus',this.onWindowFocus); if(this.versionTimer)clearInterval(this.versionTimer); this.autoRefreshSubscription?.unsubscribe(); this.stopExecutionTimer(); }
  notify(kind:'success'|'warning'|'error',message:string){this.toast={kind,message};this.cdr.detectChanges();if(this.toastTimer)clearTimeout(this.toastTimer);this.toastTimer=setTimeout(()=>{this.toast=null;this.cdr.detectChanges();},6000);}
  acceptDialog(){const dialog=this.dialog;if(!dialog)return;const value=dialog.value.trim();if(dialog.kind==='name'&&!value){this.notify('warning',this.i18n.t('Ingresá un nombre.'));return;}this.dialog=null;dialog.action(value);}
  cancelDialog(){this.dialog=null;}
  loadReports() { this.http.get<Report[]>('/api/reports').subscribe({next:rs=>{this.reports=rs;this.loadBoardSummaries();},error:e=>this.fail(e)}); }
  loadBoards() { this.http.get<Board[]>('/api/boards').subscribe({next:bs=>{this.boards=bs;this.board=bs.find(b=>b.id===this.board?.id)||bs[0]||null;this.loadBoardSummaries();},error:e=>this.fail(e)}); }
  selectBoard(b:Board) { this.board=b;this.selected=null;this.settingsOpen=false;this.reportPickerOpen=false;this.customizing=false;this.loadBoardSummaries(); }
  addBoard() {this.dialog={kind:'name',title:this.i18n.t('Nuevo tablero'),message:this.i18n.t('Elegí el nombre de la nueva solapa.'),value:this.i18n.t('Nuevo tablero'),acceptLabel:this.i18n.t('Crear tablero'),action:name=>this.http.post<Board>('/api/boards',{name}).subscribe({next:b=>{this.boards.push(b);this.selectBoard(b);this.notify('success',this.i18n.t('Tablero creado.'));},error:e=>this.fail(e)})};}
  renameBoard() {if(!this.board)return;const id=this.board.id;this.dialog={kind:'name',title:this.i18n.t('Cambiar nombre'),message:this.i18n.t('Nombre visible en la solapa.'),value:this.board.name,acceptLabel:this.i18n.t('Guardar'),action:name=>this.http.put<Board>(`/api/boards/${id}`,{name}).subscribe({next:b=>{this.boards=this.boards.map(x=>x.id===b.id?b:x);this.board=b;this.notify('success',this.i18n.t('Nombre actualizado.'));},error:e=>this.fail(e)})};}
  deleteBoard(){if(!this.board||this.boards.length<=1)return;const id=this.board.id,name=this.board.name;this.dialog={kind:'confirm',title:this.i18n.t('Eliminar tablero'),message:this.i18n.t('¿Eliminar "{name}"? Los reportes y sus fotos se conservan.',{name:this.i18n.t(name)}),value:'',acceptLabel:this.i18n.t('Eliminar tablero'),action:()=>this.http.delete(`/api/boards/${id}`).subscribe({next:()=>{this.boards=this.boards.filter(b=>b.id!==id);this.selectBoard(this.boards[0]);this.notify('success',this.i18n.t('Tablero eliminado.'));},error:e=>this.fail(e)})};}
  boardReports() {return (this.board?.reports||[]).map(link=>({link,report:this.reports.find(r=>r.id===link.reportId)})).filter(x=>!!x.report);}
  // boardReports() builds new objects on every render: without tracking by id, *ngFor would recreate each report section
  // (and the tables inside it, losing their open groups, filters and sort) every time the screen redraws.
  trackReport(_:number,item:{link:{reportId:number}}){return item.link.reportId;}
  trackCard(_:number,card:Card){return card.id;}
  addExistingReport() {if(!this.board)return;this.reportPickerOpen=true;}
  availableReports():PickerItem[] {return this.reports.filter(r=>!this.board?.reports.some(x=>x.reportId===r.id)).map(r=>({id:r.id,label:r.name,detail:this.i18n.t('{rows} filas · {date}',{rows:this.i18n.num(r.rowCount),date:r.refreshedAt?this.i18n.date(r.refreshedAt):this.i18n.t('sin ejecutar')})}));}
  chooseExistingReport(id:number) {this.attachReport(id);this.reportPickerOpen=false;}
  attachReport(reportId:number,cards:Card[]=[],openEditor=false){if(!this.board)return;this.http.post<Board>(`/api/boards/${this.board.id}/reports`,{reportId,cards}).subscribe({next:b=>{this.board=b;this.boards=this.boards.map(x=>x.id===b.id?b:x);this.loadBoardSummaries();this.notify('success',this.i18n.t('Reporte añadido al tablero.'));if(openEditor)this.editReport(reportId);},error:e=>this.fail(e)});}
  removeFromBoard(reportId:number){if(!this.board)return;const boardId=this.board.id;this.dialog={kind:'confirm',title:this.i18n.t('Quitar reporte'),message:this.i18n.t('¿Quitar este reporte del tablero? Su consulta y su foto se conservan.'),value:'',acceptLabel:this.i18n.t('Quitar reporte'),action:()=>this.http.delete<Board>(`/api/boards/${boardId}/reports/${reportId}`).subscribe({next:b=>{this.board=b;this.boards=this.boards.map(x=>x.id===b.id?b:x);this.notify('success',this.i18n.t('Reporte quitado del tablero.'));},error:e=>this.fail(e)})};}
  moveReport(reportId:number,direction:number){if(!this.board)return;const links=[...this.board.reports].sort((a,b)=>a.position-b.position);const index=links.findIndex(x=>x.reportId===reportId),other=links[index+direction];if(!other)return;const current=links[index];this.http.put<Board>(`/api/boards/${this.board.id}/reports/${reportId}`,{position:other.position}).subscribe({next:()=>{this.http.put<Board>(`/api/boards/${this.board!.id}/reports/${other.reportId}`,{position:current.position}).subscribe({next:b=>{this.board=b;this.boards=this.boards.map(x=>x.id===b.id?b:x);},error:e=>this.fail(e)});},error:e=>this.fail(e)});}
  editReport(reportId:number,mode:'view'|'edit'='edit'){this.checkVersion(true);const report=this.reports.find(r=>r.id===reportId),link=this.board?.reports.find(x=>x.reportId===reportId);if(!report||!link)return;this.selected={...report,cards:structuredClone(link.cards)};this.editorMode=mode;this.cronExpression=report.schedule.startsWith('cron:')?report.schedule.slice(5):'';this.settingsOpen=true;this.error='';this.sourceDrafts={};if(report.source==='mongo')this.openMongoEditor();else if(report.source==='join')this.openJoinEditor();else this.loadSqlDatabases();this.loadPage(1);this.cardPreviews={};this.refreshCardPreview(0);this.maybeStartTour('editor');}
  closeEditor(){this.cardPreviews={};this.settingsOpen=false;this.selected=null;this.previewToken='';this.previewQuery='';this.error='';}
  executeFromBoard(reportId:number){this.editReport(reportId);this.settingsOpen=false;this.execute();}
  select(report: Report) { this.selected=report; this.cronExpression=report.schedule.startsWith('cron:')?report.schedule.slice(5):''; this.error='';this.loadPage(1);this.loadSummary(); }
  scheduleChoice() { return this.selected?.schedule.startsWith('cron:')?'cron':this.selected?.schedule || 'off'; }
  changeSchedule(choice:string) { if(this.selected)this.selected.schedule=choice==='cron'?'cron:'+this.cronExpression:choice; }
  updateCron() { if(this.selected)this.selected.schedule='cron:'+this.cronExpression; }
  addReport() {if(!this.board)return;this.checkVersion(true);this.editorMode='create';this.selected={id:0,name:this.i18n.t('Nuevo reporte'),source:this.config.configured||!this.config.mongoConfigured?'sql':'mongo',sqlDatabase:null,query:'',cards:[],refreshedAt:null,rowCount:0,queryDurationMs:null,totalDurationMs:null,schedule:'off',scheduleError:null,nextRunAt:null};this.previewToken='';this.previewQuery='';this.page={rows:[],page:1,pageSize:50,total:0};this.settingsOpen=true;this.error='';this.sourceDrafts={};if(this.selected.source==='mongo')this.openMongoEditor();else this.loadSqlDatabases();this.maybeStartTour('editor');}
  previewDraft(){if(!this.selected||this.editorMode!=='create'||this.busy)return;const query=this.selected.query,source=this.selected.source,key=this.draftKey();this.busy=true;this.executing=true;this.previewOpen=true;this.error='';this.notice='';this.previewToken='';this.startExecutionTimer();this.http.post<{token:string;rowCount:number;queryDurationMs:number;totalDurationMs:number;joinInfo?:{baseRows:number;lookupRows:number;matched:number;unmatched:number;duplicatedKeys:number}|null}>('/api/preview',{query,source,sqlDatabase:source==='sql'?(this.selected.sqlDatabase||null):null}).subscribe({next:result=>{this.busy=false;this.executing=false;this.stopExecutionTimer();this.previewToken=result.token;this.previewQuery=key;this.selected!.rowCount=result.rowCount;this.selected!.queryDurationMs=result.queryDurationMs;this.selected!.totalDurationMs=result.totalDurationMs;const n=(v:number)=>this.i18n.num(v);this.notice=this.i18n.t('Vista previa lista: {rows} filas. {source} {query} s; total {total} s.',{rows:n(result.rowCount),source:this.sourceLabel(source),query:this.seconds(result.queryDurationMs),total:this.seconds(result.totalDurationMs)})+(result.joinInfo?' '+this.i18n.t('Unión: {matched} de {base} filas del base encontraron pareja',{matched:n(result.joinInfo.matched),base:n(result.joinInfo.baseRows)})+(result.joinInfo.unmatched?this.i18n.t(', {n} sin pareja',{n:n(result.joinInfo.unmatched)}):"")+(result.joinInfo.duplicatedKeys?this.i18n.t('; {n} claves aparecen repetidas en el reporte de búsqueda y multiplican filas',{n:n(result.joinInfo.duplicatedKeys)}):"")+'.':"");this.notify('success',this.notice);this.loadPage(1);this.refreshCardPreview(0);},error:e=>this.fail(e)});}
  save(close=false) {
    if(!this.selected||!this.board||this.editorMode==='view')return;
    if(this.editorMode==='create'&&(!this.previewToken||this.previewQuery!==this.draftKey())){this.notify('warning',this.i18n.t('Ejecutá la vista previa de esta consulta antes de crear el reporte.'));return;}
    this.busy=true;
    const draft=this.selected,cards=structuredClone(draft.cards);
    if(this.editorMode==='create'){
      const token=this.previewToken;
      this.http.post<Report>('/api/reports',{name:draft.name}).subscribe({next:r=>{
        this.http.put<Report>(`/api/reports/${r.id}`,{...draft,id:r.id,cards:undefined}).subscribe({next:()=>{
          this.http.post<Report>(`/api/reports/${r.id}/commit-preview`,{token}).subscribe({next:saved=>{
            this.http.post<Board>(`/api/boards/${this.board!.id}/reports`,{reportId:r.id,cards}).subscribe({next:b=>{
              this.board=b;this.boards=this.boards.map(x=>x.id===b.id?b:x);this.reports.unshift(saved);
              this.selected={...saved,cards};this.editorMode='edit';this.previewToken='';this.busy=false;
              this.notice=this.i18n.t('Reporte creado con la foto de la vista previa');this.notify('success',this.notice);if(close){this.closeEditor();this.reloadBoard();}else this.loadBoardSummaries();
            },error:e=>this.fail(e)});
          },error:e=>this.fail(e)});
        },error:e=>this.fail(e)});
      },error:e=>this.fail(e)});
      return;
    }
    this.http.put<Report>(`/api/reports/${draft.id}`,{...draft,cards:undefined}).subscribe({next:r=>{
      this.http.put<Board>(`/api/boards/${this.board!.id}/reports/${r.id}`,{cards}).subscribe({next:b=>{
        this.board=b;this.boards=this.boards.map(x=>x.id===b.id?b:x);this.selected={...r,cards};
        this.reports=this.reports.map(x=>x.id===r.id?r:x);this.busy=false;
        this.notice=this.i18n.t('Configuración guardada');this.notify('success',this.notice);if(close){this.closeEditor();this.reloadBoard();}else this.loadBoardSummaries();
      },error:e=>this.fail(e)});
    },error:e=>this.fail(e)});
  }
  execute() { if(!this.selected)return;this.busy=true;this.executing=true;this.previewOpen=true;this.error='';this.notice='';this.startExecutionTimer();const id=this.selected.id;this.saveForExecution(id); }
  private saveForExecution(id:number){const selected=this.selected!;this.http.put<Report>(`/api/reports/${id}`,{...selected,cards:undefined}).subscribe({next:r=>{this.http.post<{rowCount:number;refreshedAt:string;queryDurationMs:number;totalDurationMs:number}>(`/api/reports/${id}/execute`,{}).subscribe({next:result=>{this.busy=false;this.executing=false;this.stopExecutionTimer();this.selected={...r,...result,cards:selected.cards};this.reports=this.reports.map(item=>item.id===id?{...r,...result}:item);this.notice=this.i18n.t('Foto actualizada: {rows} filas. {source} {query} s; total {total} s.',{rows:this.i18n.num(result.rowCount),source:this.sourceLabel(r.source),query:this.seconds(result.queryDurationMs),total:this.seconds(result.totalDurationMs)});this.notify('success',this.notice);this.loadPage(1);this.loadBoardSummaries();this.refreshCardPreview(0);},error:e=>this.fail(e)});},error:e=>this.fail(e)});}
  // Reloads reports and boards from the API (no query is executed) and recalculates the indicators on screen.
  reloadBoard() { forkJoin({reports:this.http.get<Report[]>('/api/reports'),boards:this.http.get<Board[]>('/api/boards')}).subscribe({next:data=>{this.reports=data.reports;this.boards=data.boards;this.board=data.boards.find(b=>b.id===this.board?.id)||data.boards[0]||null;this.summariesByReport={};this.loadBoardSummaries();this.cdr.detectChanges();},error:e=>this.fail(e)}); }
  refreshScreen() { this.refreshing=true;this.error='';this.notice='';this.http.get<Report[]>('/api/reports').subscribe({next:reports=>{this.reports=reports;this.loadBoardSummaries();this.refreshing=false;this.notice=this.i18n.t('Tablero actualizado sin ejecutar consultas.');this.notify('success',this.notice);},error:e=>{this.refreshing=false;this.fail(e)}}); }
  toggleAutoRefresh() { this.autoRefresh=!this.autoRefresh;this.autoRefreshSubscription?.unsubscribe();this.autoRefreshSubscription=this.autoRefresh?interval(5000).subscribe(()=>this.pollForChanges()):null;this.notice=this.autoRefresh?this.i18n.t('Actualización automática activada: verifica la foto cada 5 segundos.'):this.i18n.t('Actualización automática desactivada.'); }
  private pollForChanges() { if(this.polling||this.busy||this.refreshing||this.settingsOpen)return;this.polling=true;this.http.get<Report[]>('/api/reports').subscribe({next:reports=>{this.polling=false;const changed=reports.some(r=>this.board?.reports.some(link=>link.reportId===r.id&&this.reports.find(old=>old.id===r.id)?.refreshedAt!==r.refreshedAt));this.reports=reports;if(changed){this.loadBoardSummaries();this.notice=this.i18n.t('Se detectaron nuevas fotos en el tablero.');}this.cdr.detectChanges();},error:()=>{this.polling=false;this.error=this.i18n.t('No se pudo verificar si hay una foto nueva.');this.cdr.detectChanges();}}); }
  private startExecutionTimer() { this.executionStartedAt=Date.now();this.executionElapsedSeconds=0;this.executionTimer=setInterval(()=>{this.executionElapsedSeconds=Math.floor((Date.now()-this.executionStartedAt)/1000);this.cdr.detectChanges();},1000); }
  private stopExecutionTimer() { if(this.executionTimer){clearInterval(this.executionTimer);this.executionTimer=null;} }
  // Live preview of the indicators being edited: computed by the server on the snapshot (or the unsaved preview) without saving.
  cardPreviews: Record<string,Summary> = {};
  readonly noRows: Record<string,unknown>[] = [];
  cardPreviewLoading = false;
  private cardPreviewTimer: ReturnType<typeof setTimeout>|null = null;
  refreshCardPreview(delay=350) {
    if(this.cardPreviewTimer)clearTimeout(this.cardPreviewTimer);
    this.cardPreviewTimer=setTimeout(()=>{
      const s=this.selected;
      if(!s||!s.cards.length){this.cardPreviews={};return;}
      const body=this.editorMode==='create'?(this.previewToken?{token:this.previewToken,cards:s.cards}:null):{reportId:s.id,cards:s.cards};
      if(!body){this.cardPreviews={};this.cdr.detectChanges();return;}
      this.cardPreviewLoading=true;
      this.http.post<Summary[]>('/api/summary-preview',body).subscribe({next:list=>{this.cardPreviews=Object.fromEntries(list.map(x=>[x.id,x]));this.cardPreviewLoading=false;this.cdr.detectChanges();},error:()=>{this.cardPreviewLoading=false;this.cdr.detectChanges();}});
    },delay);
  }
  hasCardPreviewData() { return this.editorMode==='create' ? !!this.previewToken : !!this.selected?.refreshedAt; }
  cardPreviewValue(id:string) { return this.cardPreviews[id]?.values.reduce((sum,v)=>sum+v.value,0) ?? 0; }
  cardPreviewGroups(id:string):MetricGroup[] { return this.cardPreviews[id]?.values || []; }
  sourceLabel(source?:Source) { return source==='mongo' ? 'MongoDB' : source==='join' ? this.i18n.t('Combinado') : 'SQL'; }
  // A combined report only reads other reports' snapshots; the server checks each source when it runs them.
  canRun(source?:Source) { return source==='mongo' ? !!this.config.mongoConfigured : source==='join' ? !!(this.config.configured||this.config.mongoConfigured) : !!this.config.configured; }
  // Problems may come from the server in Spanish: known texts are translated, the rest are shown as received.
  sourceProblem(source?:Source) { return this.i18n.t(source==='mongo' ? (this.config.mongoProblem || 'falta un usuario MongoDB de solo lectura') : source==='join' ? 'no hay ningún origen SQL ni MongoDB disponible' : (this.config.connectionProblem || 'falta una cuenta SQL de solo lectura')); }
  // "Combinado": joins two sides (base + lookup) on one or more field pairs; each side is a report or a query of its own.
  joinForm: JoinForm = emptyJoinForm();
  joinFields: Record<number,string[]> = {};
  readonly joinSides: JoinSideKey[] = ['base','lookup'];
  // Fields of a side written as a query come from running it once ("Probar consulta").
  sideTest: Record<JoinSideKey,{fields:string[];rowCount:number|null;error:string;running:boolean}> = { base:{fields:[],rowCount:null,error:'',running:false}, lookup:{fields:[],rowCount:null,error:'',running:false} };
  openJoinEditor() {
    this.joinPreview={running:false,error:'',columns:[],rows:[],rowCount:null,info:null};
    this.joinForm=joinFormFrom(this.selected?.query||'');
    for(const k of this.joinSides){ this.sideTest[k]={fields:[],rowCount:null,error:'',running:false}; const s=this.joinForm[k]; if(s.kind==='report')this.loadReportFields(s.reportId); else if(s.query.trim())this.testJoinSide(k); }
  }
  joinCandidates() { return this.reports.filter(r=>r.source!=='join'&&r.id!==this.selected?.id); }
  loadReportFields(id:number|null) {
    if(!id||this.joinFields[id])return;
    this.http.get<Page>(`/api/reports/${id}/rows?page=1`).subscribe({next:p=>{this.joinFields[id]=p.rows.length?Object.keys(p.rows[0]):[];this.cdr.detectChanges();},error:()=>{this.joinFields[id]=[];}});
  }
  sideFields(k:JoinSideKey) { const s=this.joinForm[k]; return s.kind==='report'?(s.reportId?this.joinFields[s.reportId]||[]:[]):this.sideTest[k].fields; }
  sideName(k:JoinSideKey) { const s=this.joinForm[k]; return s.kind==='report'?this.reportName(s.reportId):this.i18n.t('consulta {source} propia',{source:s.source==='mongo'?'MongoDB':'SQL'}); }
  setSideKind(k:JoinSideKey,kind:'report'|'query') { this.joinForm[k].kind=kind; if(k==='lookup')this.joinForm.columns=[]; this.syncJoinQuery(); }
  setJoinReport(k:JoinSideKey,value:number|null) {
    const id=value?Number(value):null; this.joinForm[k].reportId=id; this.loadReportFields(id);
    if(k==='lookup')this.joinForm.columns=[];
    this.syncJoinQuery();
  }
  testJoinSide(k:JoinSideKey) {
    const s=this.joinForm[k]; const test=this.sideTest[k];
    if(!s.query.trim()){test.error=this.i18n.t('Escribí la consulta.');return;}
    test.running=true;test.error='';this.cdr.detectChanges();
    this.http.post<{token:string;rowCount:number}>('/api/preview',{source:s.source,query:s.query,sqlDatabase:s.source==='sql'?s.sqlDatabase||null:null}).subscribe({
      next:r=>this.http.get<Page>(`/api/preview/${r.token}/rows?page=1`).subscribe({next:p=>{test.fields=p.rows.length?Object.keys(p.rows[0]):[];test.rowCount=r.rowCount;test.running=false;this.cdr.detectChanges();},error:e=>{test.running=false;test.error=this.i18n.t(e?.error?.message||'No se pudo leer el resultado');this.cdr.detectChanges();}}),
      error:e=>{test.running=false;test.fields=[];test.rowCount=null;test.error=this.i18n.t(e?.error?.message||'La consulta falló');this.cdr.detectChanges();}
    });
  }
  // Help shown by the "?" buttons of the board in edit mode ("Personalizar tablero").
  readonly boardHelp = {
    editing: 'Estás en modo edición: podés agregar solapas y reportes, ordenarlos, editarlos o quitarlos. Lo de cada reporte se guarda desde su editor. Cuando termines, tocá "✓ Terminar edición": quien mire el tablero no ve estos controles.',
    tabs: 'Cada solapa es un tablero con sus propios reportes. "＋ Añadir solapa" crea uno nuevo, "✎ Nombre" le cambia el nombre y "Eliminar tablero" lo borra (los reportes y sus fotos se conservan y se pueden usar en otra solapa).',
    refresh: '"↻ Refrescar tablero" vuelve a leer las fotos guardadas, sin consultar las bases. "○ Automático" lo hace cada 5 segundos mientras la pantalla está abierta. Para traer datos nuevos de la base se usa "↻ Actualizar foto" en cada reporte, o su ejecución automática.',
    reportActions: '↑ ↓ cambian el orden en el tablero. "Ver" abre el reporte sin poder modificarlo y "⚙ Editar" cambia su consulta, su ejecución automática y sus indicadores. "↻ Actualizar foto" vuelve a consultar la base y guarda el resultado. "Quitar" lo saca de este tablero: el reporte y su foto se conservan y podés volver a añadirlo.',
    indicators: 'Los indicadores se calculan sobre la foto del reporte, sin consultar la base. "Indicador / barras" cuenta, suma o promedia, con agrupación opcional. "Tabla" muestra filas o grupos con detalle, filtros y exportación a Excel. Son propios de este tablero: si el reporte está en otra solapa, allá tiene los suyos.',
    add: '"＋ Nuevo reporte" crea un reporte con su propia consulta: SQL, MongoDB o Combinado (une dos fuentes). "＋ Añadir reporte existente" reutiliza uno ya creado: comparte la foto con el original y acá le armás indicadores propios.'
  };
  // Help shown by the "?" buttons of the combined report editor.
  readonly joinHelp = {
    combined: 'Une dos fuentes de datos en un solo reporte, como un JOIN de SQL. Elegí el lado base (la lista principal), el lado de búsqueda (de donde se completan datos), los campos que tienen el mismo dato en los dos y qué columnas llevar. El resultado se guarda como la foto de este reporte y sobre él armás indicadores y tablas.',
    base: 'Es la lista principal: el reporte final tiene una fila por cada fila de este lado (o más, si en el lado de búsqueda hay varias coincidencias). Puede ser un reporte que ya existe, aunque no esté en ningún tablero, o una consulta propia.',
    lookup: 'De acá se completan datos. Para cada fila del base se buscan las filas de este lado con el mismo valor en los campos de unión y se le agregan las columnas que elijas. Ejemplo: el base trae pedidos con InstanceID y este lado trae la tabla de instancias con su nombre.',
    query: 'Escribí la consulta y usá "Probar consulta" para cargar sus campos. SQL: un SELECT o un lote de solo lectura (SET, DECLARE, tablas #temporales, EXEC). MongoDB: {collection: \'Order\', filter: {...}, projection: {...}} o {collection, pipeline: [...]}, con la sintaxis de Compass. Se ejecuta cada vez que se actualiza el combinado.',
    keys: 'Elegí el campo del base y el del lado de búsqueda que guardan el mismo dato, por ejemplo InstanceID = InstanceID. Si hace falta más de un campo para identificar la fila (por ejemplo instancia y depósito), agregá otro par. Los valores se comparan como texto, sin mayúsculas ni espacios: 123 y "123" coinciden.',
    baseColumns: 'Qué columnas del lado base pasan al reporte final. Si no marcás ninguna, pasan todas. Los campos de unión sirven para unir aunque no los lleves.',
    lookupColumns: 'Qué columnas del lado de búsqueda se agregan a cada fila. Si no marcás ninguna, se traen todas menos las de unión. Si una ya existe en el base, se renombra con busqueda_ adelante, o con tu prefijo si pusiste uno.',
    type: 'Qué pasa con las filas del base que no encuentran pareja. Conservarlas (LEFT JOIN): quedan en el reporte con las columnas traídas vacías. Descartarlas (INNER JOIN): solo quedan las filas que encontraron pareja.',
    prefix: 'Texto opcional que se antepone a todas las columnas traídas, para distinguir de dónde viene cada dato. Ejemplo: con inst_, InstanceName pasa a llamarse inst_InstanceName.',
    refresh: 'Antes de unir, vuelve a ejecutar los reportes de origen para trabajar con datos frescos. Si lo desmarcás, se usa la última foto que tengan. Las consultas propias se ejecutan siempre.',
    preview: 'Muestra las primeras filas del reporte final tal como las vas a ver en indicadores y tablas, sin guardar nada. Para no tardar, usa la última foto de los reportes de origen sin actualizarlos.'
  };
  // Hints with markup (<code>), shown with [innerHTML] after translating them.
  readonly hints = {
    mongoSyntax: 'Se escribe igual que en Compass: <code>ISODate(\'…\')</code>, <code>ObjectId(\'…\')</code>, claves sin comillas y comillas simples. No se permiten <code>$out</code>, <code>$merge</code>, <code>$where</code> ni <code>$function</code>. Las fechas de <code>ISODate</code> con <code>Z</code> están en UTC.',
    joinCompare: 'Las consultas propias se ejecutan cada vez que se actualiza el combinado. El valor de los campos se compara como texto, sin mayúsculas ni espacios: <code>123</code> y <code>"123"</code> coinciden. Si una columna traída ya existe en el base, se le agrega el prefijo <code>busqueda_</code>.'
  };
  // Preview of the combined result as the end user will see it (first rows, chosen columns), without saving.
  joinPreview: {running:boolean;error:string;columns:string[];rows:Record<string,unknown>[];rowCount:number|null;info:{matched:number;unmatched:number;baseRows:number;duplicatedKeys:number}|null} = {running:false,error:'',columns:[],rows:[],rowCount:null,info:null};
  runJoinPreview() {
    const p=this.joinPreview;
    if(!this.selected?.query){p.error=this.i18n.t('Completá los dos lados y los campos de unión.');this.cdr.detectChanges();return;}
    let spec:any; try{spec=JSON.parse(this.selected.query);}catch{p.error=this.i18n.t('La configuración no es válida.');return;}
    spec.refresh=false;
    p.running=true;p.error='';this.cdr.detectChanges();
    this.http.post<{token:string;rowCount:number;joinInfo:any}>('/api/preview',{source:'join',query:JSON.stringify(spec)}).subscribe({
      next:r=>this.http.get<Page>(`/api/preview/${r.token}/rows?page=1`).subscribe({next:page=>{p.rows=page.rows.slice(0,10);p.columns=page.rows.length?Object.keys(page.rows[0]):[];p.rowCount=r.rowCount;p.info=r.joinInfo;p.running=false;this.cdr.detectChanges();},error:e=>{p.running=false;p.error=this.i18n.t(e?.error?.message||'No se pudo leer la vista previa');this.cdr.detectChanges();}}),
      error:e=>{p.running=false;p.rows=[];p.columns=[];p.rowCount=null;p.info=null;p.error=this.i18n.t(e?.error?.message||'No se pudo armar la vista previa');this.cdr.detectChanges();}
    });
  }
  showCell(v:unknown){return v===null||v===undefined||v===''?'—':String(v);}
  joinSidePlaceholder(s:JoinSide) { return s.source==='mongo' ? "{collection: 'Order', filter: {OrderDate: {$gte: ISODate('2026-12-01T00:00:00.000Z')}}, projection: {InstanceID: 1, OrderCode: 1}}" : 'SELECT InstanceID, InstanceName FROM Instance'; }
  addJoinKey() { this.joinForm.keys.push({base:'',lookup:''}); this.syncJoinQuery(); }
  removeJoinKey(i:number) { this.joinForm.keys.splice(i,1); this.syncJoinQuery(); }
  toggleJoinColumn(field:string) { const list=this.joinForm.columns; const i=list.indexOf(field); if(i>=0)list.splice(i,1); else list.push(field); this.syncJoinQuery(); }
  toggleJoinBaseColumn(field:string) { const list=this.joinForm.baseColumns; const i=list.indexOf(field); if(i>=0)list.splice(i,1); else list.push(field); this.syncJoinQuery(); }
  setJoinColumns(which:'base'|'lookup',all:boolean) { const list=all?[...this.sideFields(which)]:[]; if(which==='base')this.joinForm.baseColumns=list; else this.joinForm.columns=list; this.syncJoinQuery(); }
  // Columns the combined report will have, with the same naming rules as the server (prefix / busqueda_ on collisions).
  joinResultColumns() {
    const f=this.joinForm, keyLookup=new Set(f.keys.map(k=>k.lookup));
    const base=f.baseColumns.length?f.baseColumns:this.sideFields('base');
    const lookup=f.columns.length?f.columns:this.sideFields('lookup').filter(c=>!keyLookup.has(c));
    const baseSet=new Set(base);
    return { base, lookup: lookup.map(c=>f.prefix?f.prefix+c:(baseSet.has(c)?`busqueda_${c}`:c)) };
  }
  syncJoinQuery() { if(this.selected?.source==='join')this.selected.query=joinQueryFrom(this.joinForm); }
  reportName(id:number|null) { return this.reports.find(r=>r.id===id)?.name||''; }
  queryPlaceholder() { return this.selected?.source==='mongo' ? '{"collection":"orders","filter":{"status":"open"},"projection":{"_id":1,"total":1},"sort":{"createdAt":-1},"limit":100}' : 'SELECT TOP 100 InstanceID, SaleOrderID FROM SaleOrder'; }
  // Switching source keeps each source's draft, so toggling back does not lose what was written.
  private sourceDrafts: Partial<Record<Source,string>> = {};
  changeSource(source:Source) {
    if(!this.selected||this.selected.source===source)return;
    this.sourceDrafts[this.selected.source]=this.selected.query;
    this.selected.source=source;
    this.selected.query=this.sourceDrafts[source]??'';
    if(source==='mongo')this.openMongoEditor();else if(source==='join')this.openJoinEditor();else this.loadSqlDatabases();
    if(this.editorMode==='create'){this.previewToken='';this.page={rows:[],page:1,pageSize:50,total:0};}
  }
  // Compass-like editor: each part is written in shell syntax and stored as text inside the report's JSON query.
  mongoForm: MongoForm = emptyMongoForm();
  mongoCollections: string[] = [];
  mongoCollectionsLoading = false;
  mongoDatabases: string[] = [];
  private mongoCollectionsFor: string|null = null;
  openMongoEditor() { this.mongoForm=mongoFormFrom(this.selected?.query||''); this.loadMongoDatabases(); this.loadMongoCollections(); }
  // Suggestions only: both fields also accept any name typed by hand.
  loadMongoDatabases() {
    if(!this.config.mongoConfigured||this.mongoDatabases.length)return;
    this.http.get<string[]>('/api/mongo/databases').subscribe({next:names=>{this.mongoDatabases=names;this.cdr.detectChanges();},error:()=>{}});
  }
  loadMongoCollections() {
    const database=this.mongoForm.database.trim();
    if(!this.config.mongoConfigured||this.mongoCollectionsFor===database)return;
    this.mongoCollectionsFor=database;this.mongoCollectionsLoading=true;this.mongoCollections=[];
    this.http.get<string[]>('/api/mongo/collections',{params:database?{database}:{}}).subscribe({next:names=>{if(this.mongoCollectionsFor===database)this.mongoCollections=names;this.mongoCollectionsLoading=false;this.cdr.detectChanges();},error:()=>{this.mongoCollectionsLoading=false;this.cdr.detectChanges();}});
  }
  mongoDatabaseLabel() { return this.mongoForm.database.trim() || this.config.mongoDatabase; }
  setMongoMode(mode:MongoForm['mode']) { this.mongoForm.mode=mode; this.syncMongoQuery(); }
  syncMongoQuery() { if(this.selected?.source==='mongo')this.selected.query=mongoQueryFrom(this.mongoForm); }
  draftKey() { return this.selected ? `${this.selected.source}\n${this.selected.source==='sql'?(this.selected.sqlDatabase||''):''}\n${this.selected.query}` : ''; }
  // SQL: optional database per report (empty = the configured one); suggestions come from the databases the account can open.
  sqlDatabases: string[] = [];
  loadSqlDatabases() {
    if(!this.config.configured||this.sqlDatabases.length)return;
    this.http.get<string[]>('/api/sql/databases').subscribe({next:names=>{this.sqlDatabases=names;this.cdr.detectChanges();},error:()=>{}});
  }
  sqlDatabaseLabel(report?:Report|null) { return report?.sqlDatabase || this.config.database; }
  seconds(milliseconds:number) { return this.i18n.num(milliseconds/1000,2,2); }
  loadPage(page:number) { if(!this.selected)return;const url=this.editorMode==='create'&&this.previewToken?`/api/preview/${this.previewToken}/rows?page=${page}`:`/api/reports/${this.selected.id}/rows?page=${page}`;if(this.editorMode==='create'&&!this.previewToken)return;this.http.get<Page>(url).subscribe({next:p=>{this.page=p;this.cdr.detectChanges();},error:e=>this.fail(e)}); }
  loadSummary() {if(!this.selected||!this.board)return;this.loadSummaryFor(this.selected.id);}
  loadSummaryFor(id:number){if(!this.board)return;this.http.get<Summary[]>(`/api/reports/${id}/summary?boardId=${this.board.id}`).subscribe({next:s=>{this.summariesByReport[id]=s;this.cdr.detectChanges();},error:e=>this.fail(e)});}
  loadBoardSummaries(){for(const link of this.board?.reports||[])if(this.reports.some(r=>r.id===link.reportId))this.loadSummaryFor(link.reportId);}
  addCard(reportId?:number) {if(reportId&&(!this.selected||this.selected.id!==reportId))this.editReport(reportId);if(!this.selected)return;this.selected.cards.push({id:newId(),title:this.i18n.t('Nuevo indicador'),type:'metric',operation:'count',valueField:'',filterField:'',filterValue:'',groupField:'',minCount:0,filters:[]});this.settingsOpen=true;this.refreshCardPreview(0);}
  // Table chart helpers.
  readonly aggregateOps: {value:AggregateOp;label:string}[] = [{value:'count',label:'Cantidad'},{value:'countDistinct',label:'Cantidad de distintos'},{value:'sum',label:'Suma'},{value:'avg',label:'Promedio'},{value:'min',label:'Mínimo'},{value:'max',label:'Máximo'}];
  setCardType(card:Card,type:'metric'|'table') {
    card.type=type;
    if(type==='table'){card.columns??=[];card.groupBy??=[];card.aggregates??=[];card.filterFields??=[];card.expand??='first';card.sortDir??='asc';card.rowLimit??=20;}
    this.refreshCardPreview(0);
  }
  toggleInList(list:string[]|undefined,field:string){const items=list??[];const i=items.indexOf(field);if(i>=0)items.splice(i,1);else items.push(field);this.refreshCardPreview();return items;}
  toggleColumn(card:Card,field:string){card.columns=this.toggleInList(card.columns,field);}
  toggleFilterField(card:Card,field:string){card.filterFields=this.toggleInList(card.filterFields,field);}
  // A group field also becomes a drop-down filter of the list (it can be unchecked afterwards in "Filtros del listado").
  toggleGroupBy(card:Card,field:string){
    const adding=!card.groupBy?.includes(field);
    card.groupBy=this.toggleInList(card.groupBy,field);
    const filters=card.filterFields??=[];
    if(adding&&!filters.includes(field))filters.push(field);
    if(!adding)card.filterFields=filters.filter(f=>f!==field);
    if(card.groupBy.length&&!card.aggregates?.length)card.aggregates=[{op:'count',field:'',label:''}];
  }
  addAggregate(card:Card){(card.aggregates??=[]).push({op:'sum',field:this.fields()[0]||'',label:''});this.refreshCardPreview();}
  removeAggregate(card:Card,index:number){card.aggregates?.splice(index,1);this.refreshCardPreview();}
  aggregateName(a:Aggregate){return tableAggregateName(a);}
  // Translated text of a calculated column; aggregateName() stays the (Spanish) key used for values and the saved sort.
  aggregateLabel(a:Aggregate){return tableAggregateLabel(a,text=>this.i18n.t(text));}
  // Text of an "Ordenar por" option: calculated columns are translated, field names are shown as they are.
  outputColumnLabel(card:Card,col:string){const a=card.groupBy?.length?(card.aggregates?.length?card.aggregates:[{op:'count',field:'',label:''} as Aggregate]).find(x=>this.aggregateName(x)===col):undefined;return a?this.aggregateLabel(a):col;}
  // Columns the table outputs, used for the "Ordenar por" options.
  tableOutputColumns(card:Card){return card.groupBy?.length?[...card.groupBy,...(card.aggregates?.length?card.aggregates:[{op:'count',field:'',label:''} as Aggregate]).map(a=>this.aggregateName(a))]:(card.columns?.length?card.columns:this.fields().slice(0,8));}
  summaryFor(reportId:number,id:string){return this.summariesByReport[reportId]?.find(x=>x.id===id);}
  addFilter(card:Card) { (card.filters ??= []).push({join:'and',field:this.fields()[0] || '',type:'auto',comparison:'eq',value:''}); this.refreshCardPreview(); }
  removeFilter(card:Card,index:number) { card.filters?.splice(index,1); this.refreshCardPreview(); }
  needsValue(filter:Filter) { return filter.comparison!=='exists' && filter.comparison!=='notExists'; }
  removeCard(id:string) {if(!this.selected)return;this.selected.cards=this.selected.cards.filter(c=>c.id!==id);this.save();}
  fields() {return this.page.rows.length?Object.keys(this.page.rows[0]):[];}
  cardValue(reportId:number,id:string) {const s=this.summariesByReport[reportId]?.find(x=>x.id===id);return s?.values.reduce((sum,v)=>sum+v.value,0)??0;}
  cardGroups(reportId:number,id:string):MetricGroup[]{return this.summariesByReport[reportId]?.find(x=>x.id===id)?.values||[];}
  maxValue(s:Summary) {return Math.max(1,...s.values.map(v=>v.value));}
  fail(e:any) {this.busy=false;this.executing=false;this.stopExecutionTimer();this.error=this.i18n.t(e?.error?.message||e?.message||'Ocurrió un error');this.notify('error',this.error);}
}
