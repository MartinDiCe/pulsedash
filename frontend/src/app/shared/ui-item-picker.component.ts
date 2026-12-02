import { Component, EventEmitter, Input, Output } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { TranslatePipe } from '../i18n/translate.pipe';

export type PickerItem = {id:number;label:string;detail:string};

@Component({
  selector:'ui-item-picker',imports:[CommonModule,FormsModule,TranslatePipe],
  template:`<div class="shade" *ngIf="open" (click)="cancel.emit()"></div><div class="picker" *ngIf="open" role="dialog" aria-modal="true" aria-labelledby="picker-title"><div class="modal-header"><h2 id="picker-title">{{title | t}}</h2><button (click)="cancel.emit()" [attr.aria-label]="'Cerrar' | t">✕</button></div><div class="body"><p>{{description | t}}</p><input [(ngModel)]="search" [placeholder]="'Buscar por nombre o ID' | t" [attr.aria-label]="'Buscar' | t"><div class="items"><button *ngFor="let item of filteredItems()" (click)="choose.emit(item.id)"><strong>{{item.label}}</strong><span>{{item.detail}}</span><b>{{ 'Añadir' | t }}</b></button><p *ngIf="!filteredItems().length">{{ 'No hay elementos disponibles para añadir.' | t }}</p></div></div><div class="footer"><button (click)="cancel.emit()">{{ 'Cancelar' | t }}</button></div></div>`,
  styles:[`.shade{position:fixed;inset:0;z-index:19;background:#0e242a66}.picker{position:fixed;z-index:20;top:50%;left:50%;transform:translate(-50%,-50%);width:min(560px,94vw);max-height:85vh;background:var(--surface);border-radius:5px;box-shadow:0 15px 45px #0005;display:flex;flex-direction:column;font:14px Arial,sans-serif}.modal-header{padding:15px 20px;border-bottom:1px solid var(--border);display:flex;justify-content:space-between}.modal-header h2{margin:0;color:var(--brand-dark);font-size:20px}.body{padding:20px;overflow:auto}.body>input{box-sizing:border-box;width:100%;padding:10px;border:1px solid var(--border-strong)}.items{margin-top:15px;max-height:45vh;overflow:auto}.items button{width:100%;display:flex;justify-content:space-between;gap:10px;align-items:center;text-align:left;margin:5px 0}.items span{font-size:12px;color:var(--text-2)}.items b{color:color-mix(in srgb,#5b8a1d var(--ink),#fff)}.footer{padding:14px 20px;border-top:1px solid var(--border);text-align:right}button{padding:8px 12px;border:1px solid var(--border);border-radius:4px;background:var(--surface);cursor:pointer}`]
})
export class UiItemPickerComponent {
  private visible=false;
  @Input() set open(value:boolean){if(value&&!this.visible)this.search='';this.visible=value;}
  get open(){return this.visible;}
  @Input() title='Seleccionar';@Input() description='';@Input() items:PickerItem[]=[];
  @Output() choose=new EventEmitter<number>();@Output() cancel=new EventEmitter<void>();
  search='';
  filteredItems(){const term=this.search.trim().toLocaleLowerCase();return this.items.filter(item=>!term||item.label.toLocaleLowerCase().includes(term)||String(item.id).includes(term));}
}
