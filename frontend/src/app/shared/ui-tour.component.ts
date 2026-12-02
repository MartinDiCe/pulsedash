import { ChangeDetectorRef, Component, EventEmitter, HostListener, Input, OnChanges, OnDestroy, Output } from '@angular/core';
import { CommonModule } from '@angular/common';
import { Subscription } from 'rxjs';
import { TranslatePipe } from '../i18n/translate.pipe';
import { I18nService } from '../i18n/i18n.service';

/** One step of a guided tour. Without a selector (or when nothing matches) the step is shown centred on screen. */
export type TourStep = {
  /** CSS selectors tried in order; the first visible match is highlighted. */
  selector?: string;
  /** Spanish title and text: translated with the dictionaries like any other text. */
  title: string;
  text: string;
  /** Runs before the step is shown, e.g. to open edit mode. */
  before?: () => void;
};

// Product tour: dims the page, cuts a spotlight around the current element and explains it in a bubble next to it.
// Keyboard: → / Enter next, ← back, Esc closes.
@Component({
  selector: 'ui-tour', imports: [CommonModule, TranslatePipe],
  template: `<ng-container *ngIf="open && step as s">
<div class="tour-block" (click)="$event.stopPropagation()"></div>
<div class="tour-spot" *ngIf="spot" [style.top.px]="spot.top" [style.left.px]="spot.left" [style.width.px]="spot.width" [style.height.px]="spot.height"></div>
<div class="tour-shade" *ngIf="!spot"></div>
<section class="tour-pop" role="dialog" aria-modal="true" [attr.aria-label]="s.title | t" [class.centered]="!spot" [style.top.px]="spot ? popTop : null" [style.left.px]="spot ? popLeft : null">
  <div class="tour-progress"><span>{{ 'Paso {n} de {total}' | t:{n: index + 1, total: steps.length} }}</span><button type="button" class="tour-skip" (click)="finish()">{{ 'Saltar guía' | t }}</button></div>
  <h3>{{ s.title | t }}</h3>
  <p>{{ s.text | t }}</p>
  <div class="tour-dots" aria-hidden="true"><i *ngFor="let x of steps; let i = index" [class.on]="i === index"></i></div>
  <div class="tour-actions">
    <button type="button" (click)="back()" [disabled]="index === 0">{{ 'Anterior' | t }}</button>
    <button type="button" class="primary" (click)="next()">{{ (index === steps.length - 1 ? 'Terminar' : 'Siguiente') | t }}</button>
  </div>
</section></ng-container>`,
  styles: [`.tour-block{position:fixed;inset:0;z-index:60}
.tour-shade{position:fixed;inset:0;z-index:61;background:rgb(15 23 42 / .55)}
.tour-spot{position:fixed;z-index:61;border-radius:10px;box-shadow:0 0 0 3px var(--brand),0 0 0 9999px rgb(15 23 42 / .55);transition:top .25s,left .25s,width .25s,height .25s;pointer-events:none}
.tour-pop{position:fixed;z-index:62;width:min(380px,calc(100vw - 24px));padding:18px 18px 14px;border-radius:12px;background:var(--surface);color:var(--text);border:1px solid var(--border);box-shadow:0 18px 40px rgb(0 0 0 / .25);font:14px/1.5 var(--font);transition:top .25s,left .25s}
.tour-pop.centered{top:50%;left:50%;transform:translate(-50%,-50%)}
.tour-progress{display:flex;justify-content:space-between;align-items:center;font-size:12px;color:var(--muted)}
.tour-skip{border:0;background:none;box-shadow:none;padding:2px 4px;color:var(--muted);font-size:12px;cursor:pointer}
.tour-skip:hover{color:var(--brand-dark)}
h3{margin:8px 0 6px;font-size:17px;line-height:1.3;color:var(--text)}
p{margin:0;color:var(--text-2)}
.tour-dots{display:flex;gap:5px;margin:14px 0 12px;flex-wrap:wrap}
.tour-dots i{width:6px;height:6px;border-radius:50%;background:var(--border-strong)}
.tour-dots i.on{width:18px;border-radius:3px;background:var(--brand)}
.tour-actions{display:flex;justify-content:space-between;gap:8px}
.tour-actions button{font:inherit;font-weight:500;padding:7px 14px;border-radius:var(--radius-sm);border:1px solid var(--border-strong);background:var(--surface);color:var(--text-2);cursor:pointer}
.tour-actions button:disabled{opacity:.4;cursor:default}
.tour-actions .primary{background:var(--brand);border-color:var(--brand);color:#fff}`]
})
export class UiTourComponent implements OnChanges, OnDestroy {
  @Input() open = false;
  @Input() steps: TourStep[] = [];
  @Output() closed = new EventEmitter<void>();
  index = 0;
  spot: { top: number; left: number; width: number; height: number } | null = null;
  popTop = 0; popLeft = 0;
  private target: Element | null = null;
  private readonly langSubscription: Subscription;
  private readonly onViewportChange = () => this.measure();

  constructor(private cdr: ChangeDetectorRef, i18n: I18nService) {
    this.langSubscription = i18n.changes.subscribe(() => this.cdr.detectChanges());
  }

  get step(): TourStep | null { return this.steps[this.index] ?? null; }

  ngOnChanges() {
    if (this.open) {
      this.index = 0;
      window.addEventListener('resize', this.onViewportChange);
      window.addEventListener('scroll', this.onViewportChange, true);
      this.show();
    } else this.detach();
  }

  next() { if (this.index < this.steps.length - 1) { this.index++; this.show(); } else this.finish(); }
  back() { if (this.index > 0) { this.index--; this.show(); } }
  finish() { this.detach(); this.closed.emit(); }

  @HostListener('document:keydown', ['$event'])
  onKey(event: KeyboardEvent) {
    if (!this.open) return;
    if (event.key === 'Escape') this.finish();
    else if (event.key === 'ArrowRight' || event.key === 'Enter') { event.preventDefault(); this.next(); }
    else if (event.key === 'ArrowLeft') this.back();
  }

  // Runs the step's preparation, waits for the page to redraw, then scrolls the target into view and places the bubble.
  private show() {
    this.step?.before?.();
    this.spot = null; this.target = null;
    this.cdr.detectChanges();
    setTimeout(() => {
      this.target = this.find(this.step?.selector);
      if (this.target) this.target.scrollIntoView({ block: 'center', behavior: 'smooth' });
      setTimeout(() => this.measure(), this.target ? 350 : 0);
    }, 60);
  }

  private find(selector?: string): Element | null {
    if (!selector) return null;
    for (const part of selector.split('|')) {
      const visible = Array.from(document.querySelectorAll(part.trim())).find(e => {
        const r = e.getBoundingClientRect();
        return r.width > 0 && r.height > 0;
      });
      if (visible) return visible;
    }
    return null;
  }

  private measure() {
    if (!this.open) return;
    if (!this.target || !this.target.isConnected) { this.spot = null; this.cdr.detectChanges(); return; }
    const r = this.target.getBoundingClientRect(), pad = 6, gap = 14, width = Math.min(380, window.innerWidth - 24), height = 230;
    // Very tall elements are trimmed to the visible part of the window.
    const top = Math.max(r.top - pad, 8), bottom = Math.min(r.bottom + pad, window.innerHeight - 8);
    this.spot = { top, left: Math.max(r.left - pad, 8), width: Math.min(r.width + pad * 2, window.innerWidth - 16), height: Math.max(bottom - top, 24) };
    const below = bottom + gap, above = top - gap - height;
    this.popTop = below + height <= window.innerHeight ? below : above >= 8 ? above : Math.max(8, window.innerHeight - height - 8);
    this.popLeft = Math.min(Math.max(r.left, 12), window.innerWidth - width - 12);
    this.cdr.detectChanges();
  }

  private detach() {
    window.removeEventListener('resize', this.onViewportChange);
    window.removeEventListener('scroll', this.onViewportChange, true);
  }

  ngOnDestroy() { this.detach(); this.langSubscription.unsubscribe(); }
}
