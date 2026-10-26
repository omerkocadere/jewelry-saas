import { isSameDay } from 'date-fns';

/** The day picked, at the time of day of `clock` — the counter's own day, as every date picker here reads it. */
const atClockOf = (day: Date, clock: Date): string =>
  new Date(
    day.getFullYear(),
    day.getMonth(),
    day.getDate(),
    clock.getHours(),
    clock.getMinutes(),
    clock.getSeconds(),
  ).toISOString();

/**
 * The day a WhatsApp order was placed, as the create command takes it. Today sends nothing — the server stamps the
 * moment it is saved; an earlier day, typed later from the chat, is that day at the clock of the save, the hour the
 * chat was read being unknown.
 */
export function orderedAtOf(day: Date | null, now: Date): string | null {
  if (!day || isSameDay(day, now)) return null;
  return atClockOf(day, now);
}

/**
 * The day an order was placed, set right on an edit. Its own day sends nothing — the order keeps its moment; another
 * day is that day at the clock the order was placed at.
 */
export function editedOrderedAtOf(day: Date | null, held: string): string | null {
  const placed = new Date(held);
  if (!day || isSameDay(day, placed)) return null;
  return atClockOf(day, placed);
}
