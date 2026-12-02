import { Pipe, PipeTransform, inject } from '@angular/core';
import { I18nService } from './i18n.service';

// {{ 'Personalizar tablero' | t }} · {{ 'Foto vigente: {date} · {rows} filas' | t:{date: x, rows: y} }}
// Impure so the text follows the active language on the next redraw.
@Pipe({ name: 't', pure: false })
export class TranslatePipe implements PipeTransform {
  private readonly i18n = inject(I18nService);
  transform(text: string|null|undefined, params?: Record<string, unknown>): string {
    return this.i18n.t(text ?? '', params);
  }
}
