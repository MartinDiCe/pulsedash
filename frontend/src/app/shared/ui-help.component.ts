import { ChangeDetectorRef, Component, ElementRef, HostListener, Input, OnDestroy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { Subscription } from 'rxjs';
import { I18nService } from '../i18n/i18n.service';
import { TranslatePipe } from '../i18n/translate.pipe';

// "?" next to a setting: opens a short explanation of how to configure it; closes on a second click, outside click,
// scroll or Esc. The bubble floats over the page (position: fixed) and is kept inside the window, so containers with
// scroll (tab bar, editor panel) never clip it.
@Component({
  selector: 'ui-help', imports: [CommonModule, TranslatePipe],
  template: `<button type="button" class="q" (click)="toggle($event)" [attr.aria-expanded]="open" [attr.aria-label]="'Ayuda: {title}' | t:{title: (title | t)}">?</button><span class="pop" *ngIf="open" role="tooltip" [style.top.px]="top" [style.left.px]="left" [style.width.px]="width"><b *ngIf="title">{{title | t}}</b><span>{{text | t}}</span></span>`,
  styles: [`:host{position:relative;display:inline-flex;vertical-align:middle;margin-left:6px;font-weight:normal}
.q{width:18px;height:18px;padding:0;margin:0;border-radius:50%;border:1px solid #b9aee0;background:var(--surface);color:color-mix(in srgb,#5a4699 var(--ink),#fff);font:bold 11px/16px Arial,sans-serif;cursor:pointer;text-align:center}
.q:hover,.q[aria-expanded=true]{background:#6b5aa3;border-color:#6b5aa3;color:#fff}
.pop{position:fixed;z-index:40;padding:10px 12px;background:#2f2a40;color:#f4f2fb;border-radius:6px;box-shadow:0 6px 18px #0003;font:12px/1.45 Arial,sans-serif;text-transform:none;letter-spacing:0;white-space:normal;text-align:left;display:flex;flex-direction:column;gap:4px}
.pop b{color:color-mix(in srgb,#d9d1ff var(--ink),#fff);font-size:12px}`]
})
export class UiHelpComponent implements OnDestroy {
  @Input() title = ''; @Input() text = '';
  open = false; top = 0; left = 0; width = 320;
  private readonly onScroll = () => this.close();
  private readonly langSub: Subscription;
  constructor(private host: ElementRef<HTMLElement>, private cdr: ChangeDetectorRef, i18n: I18nService) { this.langSub = i18n.changes.subscribe(() => this.cdr.detectChanges()); }
  // The dashboard does not redraw after events on its own, so each change is drawn explicitly.
  toggle(event: Event) {
    event.preventDefault(); event.stopPropagation();
    if (this.open) { this.close(); return; }
    const r = this.host.nativeElement.getBoundingClientRect();
    this.width = Math.min(320, window.innerWidth - 24);
    this.left = Math.max(12, Math.min(r.left - 8, window.innerWidth - this.width - 12));
    this.top = r.bottom + 6;
    this.open = true;
    document.addEventListener('scroll', this.onScroll, true);
    this.cdr.detectChanges();
  }
  close() { if (!this.open) return; this.open = false; document.removeEventListener('scroll', this.onScroll, true); this.cdr.detectChanges(); }
  @HostListener('document:click', ['$event']) outside(event: Event) { if (this.open && !this.host.nativeElement.contains(event.target as Node)) this.close(); }
  @HostListener('document:keydown.escape') escape() { this.close(); }
  ngOnDestroy() { this.langSub.unsubscribe(); document.removeEventListener('scroll', this.onScroll, true); }
}
