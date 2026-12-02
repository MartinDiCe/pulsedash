import { Component, EventEmitter, Input, Output } from '@angular/core';
import { CommonModule } from '@angular/common';
import { TranslatePipe } from '../i18n/translate.pipe';

export type Toast = {kind:'success'|'warning'|'error';message:string};

@Component({
  selector:'ui-toast',imports:[CommonModule,TranslatePipe],
  template:`<div class="toast" *ngIf="toast" [class.error]="toast.kind==='error'" [class.warning]="toast.kind==='warning'" role="status"><span>{{toast.message}}</span><button (click)="close.emit()" [attr.aria-label]="'Cerrar notificación' | t">✕</button></div>`,
  styles:[`.toast{position:fixed;z-index:30;right:20px;top:20px;max-width:460px;display:flex;gap:15px;align-items:center;padding:12px 14px;background:var(--surface-alt);color:color-mix(in srgb,#3c763d var(--ink),#fff);border:1px solid color-mix(in srgb,#d6e9c6 var(--tint-border),var(--border));border-radius:5px;box-shadow:0 5px 20px #0002;font:14px Arial,sans-serif}.toast button{border:0;background:none;cursor:pointer}.error{background:color-mix(in srgb,#f2dede var(--tint),var(--surface));color:color-mix(in srgb,#a94442 var(--ink),#fff);border-color:color-mix(in srgb,#ebcccc var(--tint-border),var(--border))}.warning{background:var(--surface-alt);color:color-mix(in srgb,#8a6d3b var(--ink),#fff);border-color:color-mix(in srgb,#faebcc var(--tint-border),var(--border))}`]
})
export class UiToastComponent { @Input() toast:Toast|null=null; @Output() close=new EventEmitter<void>(); }
