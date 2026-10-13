import type { IdentityDocumentType } from '@core/api/models';
import type { TranslateFn } from '@core/i18n';
import type { IdentityBoxes, PersonBoxes } from './identity-boxes';

const PAGE_STYLE = `body{font:12pt system-ui,sans-serif;margin:14mm}h1{font-size:14pt}table{border-collapse:collapse;width:100%}
td{border:1px solid #000;padding:4px 6px;vertical-align:top;height:9mm}td:first-child{width:35%}pre{white-space:pre-wrap;font:9pt system-ui,sans-serif}
.sign{margin-top:16mm;display:flex;justify-content:space-between}.sign div{width:45%;border-top:1px solid #000;padding-top:4px}`;

/**
 * Prints the identification form — the fields, the notice and a signature line — in a window of its own, so the app's
 * print stylesheet (which prints the fiş) is not involved. The page is built with DOM calls and `textContent`, so no
 * value is ever read as markup.
 *
 * <p>A blank form is the same call with empty values: the rows keep their height, so there is room to write by hand.</p>
 */
export function printIdentityForm(
  doc: Document,
  rows: readonly (readonly [label: string, value: string])[],
  notice: string,
  title: string,
): void {
  const win = doc.defaultView?.open('', '_blank');
  if (!win) return;

  const page = win.document;
  const element = <K extends keyof HTMLElementTagNameMap>(tag: K, text?: string) => {
    const node = page.createElement(tag);
    if (text !== undefined) node.textContent = text;
    return node;
  };

  page.documentElement.lang = 'tr';
  page.title = title;
  page.head.append(element('style', PAGE_STYLE));

  const table = element('table');
  for (const [label, value] of rows) {
    const row = table.insertRow();
    row.insertCell().textContent = label;
    row.insertCell().textContent = value;
  }

  const signature = element('div');
  signature.className = 'sign';
  signature.append(element('div', 'Tarih'), element('div', 'İmza'));

  page.body.append(element('h1', title), table, element('pre', notice), signature);

  win.focus();
  win.print();
}

type Row = [label: string, value: string];

/** The form's rows — with what has been typed, or `blank` for the customer to fill in by hand. */
export function identityFormRows(
  d: IdentityBoxes,
  corporate: boolean,
  blank: boolean,
  t: TranslateFn,
): Row[] {
  const value = (text: string) => (blank ? '' : text);
  const label = (key: string) => t(`identification.field.${key}`);
  const date = (box: Date | null) => (blank || !box ? '' : box.toLocaleDateString('tr-TR'));
  const documentLabel = (type: IdentityDocumentType | null) =>
    blank || !type ? '' : t(`identification.document.${type}`);

  const personRows = (p: PersonBoxes, prefix = ''): Row[] => [
    [prefix + label('fullName'), value(p.fullName)],
    ...(p.details.isForeignNational
      ? ([
          [prefix + label('nationality'), value(p.details.nationality)],
          [prefix + label('birthPlace'), value(p.details.birthPlace)],
        ] satisfies Row[])
      : ([[prefix + label('nationalId'), value(p.nationalId)]] satisfies Row[])),
    [prefix + label('birthDate'), date(p.details.birthDate)],
    [prefix + label('documentType'), documentLabel(p.details.documentType)],
    [prefix + label('documentNumber'), value(p.details.documentNumber)],
    [prefix + label('address'), value(p.address)],
    [prefix + label('occupation'), value(p.details.occupation)],
  ];

  if (!corporate) return [...personRows(d), [label('phone'), value(d.phoneNumber)]];

  return [
    [label('companyName'), value(d.fullName)],
    [label('taxNumber'), value(d.taxNumber)],
    [label('taxOffice'), value(d.taxOffice)],
    [label('tradeRegistryNumber'), value(d.tradeRegistryNumber)],
    [label('activitySubject'), value(d.activitySubject)],
    [label('address'), value(d.address)],
    [label('phone'), value(d.phoneNumber)],
    ...personRows(d.representative, `${t('identification.representative')}: `),
  ];
}
