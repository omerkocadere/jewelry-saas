/**
 * The TC Kimlik No check: eleven digits, the first not zero, the last two check digits — the same arithmetic as the
 * backend's `TurkishIdNumber`, so a number refused here is one the server would refuse, and the other way round.
 */
export function isValidTurkishId(value: string): boolean {
  if (!/^[1-9][0-9]{10}$/.test(value)) return false;

  const d = [...value].map(Number);
  const odd = d[0] + d[2] + d[4] + d[6] + d[8];
  const even = d[1] + d[3] + d[5] + d[7];
  const tenth = (((odd * 7 - even) % 10) + 10) % 10;
  const eleventh = d.slice(0, 10).reduce((sum, digit) => sum + digit, 0) % 10;

  return d[9] === tenth && d[10] === eleventh;
}

/**
 * The Vergi Kimlik No check, as the Revenue Administration publishes it: ten digits, the last a check digit. A leading
 * zero is a digit here, unlike a TCKN's. The same arithmetic as the backend's `TurkishIdNumber.IsValidVkn`.
 */
export function isValidVkn(value: string): boolean {
  if (!/^[0-9]{10}$/.test(value)) return false;

  const d = [...value].map(Number);
  let sum = 0;
  for (let i = 0; i < 9; i++) {
    const tmp = (d[i] + (9 - i)) % 10;
    let part = (tmp * 2 ** (9 - i)) % 9;
    if (tmp !== 0 && part === 0) part = 9;
    sum += part;
  }

  return (10 - (sum % 10)) % 10 === d[9];
}

/** What a card's tax number may be: a VKN, or the TCKN a sole proprietor is taxed under. */
export function isValidTaxNumber(value: string): boolean {
  return isValidVkn(value) || isValidTurkishId(value);
}
