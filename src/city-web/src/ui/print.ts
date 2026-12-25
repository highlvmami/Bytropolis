import type * as T from '../types';
import { date, h, size, t } from './dom';

/** Yazdırma düzeni (A4). Ekranda görünmez; PDF'e yalnız bu bölüm girer. */
export function printReport(m: T.PrintMsg) {
  document.querySelector('.print')?.remove();
  const rows = (title: string, list: T.PrintMsg['largest'], last = t('report.lastUsed')) => list.length === 0 ? null : h('section', {}, h('h2', {}, title), h('table', {}, h('thead', {}, h('tr', {}, h('th', {}, t('report.name')), h('th', {}, t('report.where')), h('th', { class: 'n' }, t('report.size')), list.some((r) => r.note || r.at) ? h('th', {}, last) : null)),
    h('tbody', {}, ...list.map((r) => h('tr', {}, h('td', {}, r.name), h('td', {}, r.where), h('td', { class: 'n' }, size(r.bytes)), list.some((x) => x.note || x.at) ? h('td', {}, r.note ?? (r.at ? date(r.at) : '')) : null)))));
  const most = Math.max(1, ...m.types.map((x) => x.bytes)), fact = (k: string, v: string) => h('div', {}, h('small', {}, k), h('b', {}, v));
  document.body.append(h('article', { class: 'print' }, h('h1', {}, t('report.title')), h('p', {}, `${m.root} · ${date(Date.now())}`),
    h('div', { class: 'facts' }, fact(t('report.used'), size(m.used)), m.total ? fact(t('report.free'), size(m.free)) : null, m.total ? fact(t('report.capacity'), size(m.total)) : null, fact(t('report.files'), m.files.toLocaleString())),
    h('section', {}, h('h2', {}, t('lists.types')), h('table', {}, h('tbody', {}, ...m.types.map((x) => { const p = h('progress', { max: String(most), value: String(x.bytes) }); return h('tr', {}, h('td', {}, x.name), h('td', { class: 'w' }, p), h('td', { class: 'n' }, size(x.bytes)), h('td', { class: 'n' }, x.files.toLocaleString())); })))),
    rows(t('lists.folders'), m.folders), rows(t('lists.files'), m.largest), rows(t('lists.waste'), m.waste, t('report.why')), rows(t('lists.abandoned'), m.abandoned)));
}
