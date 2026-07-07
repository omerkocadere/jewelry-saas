import { JewelryType } from '@core/api/api-client';

/**
 * Real, user-pickable jewelry types — excludes 'Unknown', which is not a selectable type but the enum's
 * "not specified" value: pickers represent "nothing chosen" as null ("Otomatik"), and the backend resolves
 * that null to Unknown. Shared so every jewelry-type picker/filter uses the same list and label convention.
 */
export const JEWELRY_TYPES: readonly JewelryType[] = ['Ring', 'Necklace', 'Earring', 'Bracelet', 'Set'];
