import { Injectable } from '@angular/core';
import { Subject } from 'rxjs';
import { en } from './dictionaries/en';
import { pt } from './dictionaries/pt';
import { fr } from './dictionaries/fr';
import { de } from './dictionaries/de';

export type Lang = 'es'|'en'|'pt'|'fr'|'de';

// Runtime translations: the Spanish source text is the key. Unknown texts (or Spanish) are shown as written.
const DICTIONARIES: Record<Lang, Record<string,string>> = { es: {}, en, pt, fr, de };
const LOCALES: Record<Lang,string> = { es: 'es-AR', en: 'en-US', pt: 'pt-BR', fr: 'fr-FR', de: 'de-DE' };
const STORAGE_KEY = 'pulsedash.lang';

@Injectable({ providedIn: 'root' })
export class I18nService {
  readonly languages: {code:Lang;label:string}[] = [
    { code: 'es', label: 'Español' }, { code: 'en', label: 'English' }, { code: 'pt', label: 'Português' },
    { code: 'fr', label: 'Français' }, { code: 'de', label: 'Deutsch' }
  ];
  readonly changes = new Subject<Lang>();
  lang: Lang = this.initialLang();

  constructor() { document.documentElement.lang = this.lang; }

  get locale() { return LOCALES[this.lang]; }

  setLang(lang: Lang) {
    if (!(lang in DICTIONARIES)) return;
    this.lang = lang;
    try { localStorage.setItem(STORAGE_KEY, lang); } catch {}
    document.documentElement.lang = lang;
    this.changes.next(lang);
  }

  t(text: string, params?: Record<string, unknown>) {
    if (text === null || text === undefined) return '';
    let out = DICTIONARIES[this.lang][text] ?? text;
    if (params) out = out.replace(/\{(\w+)\}/g, (match, name) => name in params ? String(params[name] ?? "") : match);
    return out;
  }

  // Numbers and dates follow the active language.
  num(value: unknown, maxDecimals = 2, minDecimals = 0) {
    const n = Number(value);
    if (value === null || value === undefined || value === '' || !Number.isFinite(n)) return value === null || value === undefined ? '' : String(value);
    return n.toLocaleString(this.locale, { minimumFractionDigits: minDecimals, maximumFractionDigits: maxDecimals });
  }
  date(value: string|number|Date|null|undefined) {
    if (value === null || value === undefined || value === '') return '';
    const d = new Date(value);
    if (Number.isNaN(d.getTime())) return String(value);
    return d.toLocaleString(this.locale, { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' });
  }

  private initialLang(): Lang {
    const supported = (v: unknown): v is Lang => typeof v === 'string' && v in DICTIONARIES;
    try { const saved = localStorage.getItem(STORAGE_KEY); if (supported(saved)) return saved; } catch {}
    try { const browser = (navigator.language || '').slice(0, 2).toLowerCase(); if (supported(browser)) return browser; } catch {}
    return 'es';
  }
}
