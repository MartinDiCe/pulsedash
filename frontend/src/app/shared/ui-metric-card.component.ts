import { Component, EventEmitter, Input, Output } from '@angular/core';
import { CommonModule } from '@angular/common';
import { I18nService } from '../i18n/i18n.service';
import { TranslatePipe } from '../i18n/translate.pipe';

export type MetricGroup = {label:string;value:number};

@Component({
  selector:'ui-metric-card',imports:[CommonModule,TranslatePipe],
  template:`<article><div class="title">{{title}}<button *ngIf="configurable" (click)="configure.emit()" [attr.aria-label]="'Configurar indicador' | t">⚙</button></div><strong>{{i18n.num(value)}}</strong><small>{{operation}} {{groupField ? ' · ' + ('por {field}' | t:{field: groupField}) : ''}}</small><div class="bar" *ngFor="let group of groups | slice:0:8"><span>{{group.label}}</span><div><i [style.width.%]="group.value/maxValue()*100"></i></div><b>{{i18n.num(group.value)}}</b></div></article>`,
  styles:[`article{background:var(--surface);padding:18px;border:1px solid var(--border);border-radius:var(--radius);box-shadow:var(--shadow);min-height:115px;font:14px var(--font);color:var(--text)}.title{display:flex;justify-content:space-between;font-weight:600;color:var(--text-2)}.title button{border:0;background:none;cursor:pointer}strong{display:block;color:var(--text);font-size:28px;font-weight:700;letter-spacing:-.02em;font-variant-numeric:tabular-nums;margin:17px 0 3px}small{color:var(--muted)}.bar{display:grid;grid-template-columns:70px 1fr 45px;gap:7px;align-items:center;font-size:11px;margin-top:9px}.bar>div{height:8px;border-radius:8px;background:var(--surface-alt)}.bar i{display:block;height:100%;border-radius:8px;background:var(--brand)}`]
})
export class UiMetricCardComponent {
  @Input() title='';@Input() operation='count';@Input() groupField='';@Input() value=0;@Input() groups:MetricGroup[]=[];@Input() configurable=true;
  @Output() configure=new EventEmitter<void>();
  constructor(readonly i18n:I18nService){}
  maxValue(){return Math.max(1,...this.groups.map(g=>g.value));}
}
