/** The longest name a stage takes — `ProductionStage.NameMaxLength`. */
export const STAGE_NAME_MAX = 100;

/**
 * A stage name as the search and the picker's add row read it: case and Turkish marks set aside, so "punta" finds
 * "PUNTA" and "cila" finds "Çila" — and a typed "cilada" is not offered as a new stage when "Çilada" exists.
 */
export const foldStageName = (text: string): string =>
  text.toLocaleLowerCase('tr').normalize('NFD').replace(/\p{M}/gu, '').replaceAll('ı', 'i');
