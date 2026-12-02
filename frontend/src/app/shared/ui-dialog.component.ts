import { Component, EventEmitter, Input, Output } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { TranslatePipe } from '../i18n/translate.pipe';

export type DialogConfig = {kind:'name'|'confirm';title:string;message:string;value:string;acceptLabel:string};

@Component({
  selector:'ui-dialog',
  imports:[CommonModule,FormsModule,TranslatePipe],
  template:`<div class="shade" *ngIf="config" (click)="cancel.emit()"></div>
    <div class="modal" *ngIf="config" role="dialog" aria-modal="true" aria-labelledby="ui-dialog-title">
      <div class="modal-header"><h2 id="ui-dialog-title">{{config.title}}</h2><button (click)="cancel.emit()" [attr.aria-label]="'Cerrar' | t">✕</button></div>
      <div class="modal-body"><p>{{config.message}}</p><input *ngIf="config.kind==='name'" [(ngModel)]="config.value" (keyup.enter)="accept.emit(config.value)" [attr.aria-label]="'Nombre' | t"></div>
      <div class="modal-footer"><button (click)="cancel.emit()">{{ 'Cancelar' | t }}</button><button [class.danger]="config.kind==='confirm'" [class.primary]="config.kind==='name'" (click)="accept.emit(config.value)">{{config.acceptLabel}}</button></div>
    </div>`,
  styles:[`:host{font:14px Arial,sans-serif}.shade{position:fixed;inset:0;z-index:19;background:#0e242a66}.modal{position:fixed;z-index:20;top:50%;left:50%;transform:translate(-50%,-50%);width:min(560px,94vw);background:var(--surface);border-radius:5px;box-shadow:0 15px 45px #0005}.modal-header,.modal-footer{padding:15px 20px;display:flex;align-items:center;justify-content:space-between;border-bottom:1px solid var(--border)}.modal-header h2{margin:0;color:var(--brand-dark);font-size:20px}.modal-body{padding:20px}.modal-body p{margin:0 0 14px}.modal-body input{box-sizing:border-box;width:100%;padding:10px;border:1px solid var(--border-strong)}.modal-footer{justify-content:flex-end;border-top:1px solid var(--border);border-bottom:0;gap:8px}button{padding:8px 12px;border:1px solid var(--border);border-radius:4px;background:var(--surface);cursor:pointer}.primary{background:var(--brand);color:#fff}.danger{background:#c84444;color:#fff}`]
})
export class UiDialogComponent {
  @Input() config:DialogConfig|null=null;
  @Output() accept=new EventEmitter<string>();
  @Output() cancel=new EventEmitter<void>();
}
