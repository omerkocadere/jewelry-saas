import { TailwindColor } from './tailwind-color.types';

/**
 * Single source of truth for all Tailwind color class combinations.
 * All class strings are written statically for Tailwind JIT scanner.
 *
 * - `icon`      → icon container (bg-100 + text-600)
 * - `card`      → card wrapper   (bg-50  + border-200)
 * - `border`    → border color only (border-200), for dividers/separators
 * - `title`     → card title text
 * - `value`     → main metric value
 * - `secondary` → subtitle / badge text
 */
export const TAILWIND_COLORS: Record<
  TailwindColor,
  { icon: string; card: string; border: string; title: string; value: string; secondary: string }
> = {
  slate: {
    icon: 'bg-slate-100 text-slate-600',
    card: 'bg-slate-50 border-slate-200',
    border: 'border-slate-200',
    title: 'text-slate-600',
    value: 'text-slate-800',
    secondary: 'text-slate-500',
  },
  gray: {
    icon: 'bg-gray-100 text-gray-600',
    card: 'bg-gray-50 border-gray-200',
    border: 'border-gray-200',
    title: 'text-gray-600',
    value: 'text-gray-800',
    secondary: 'text-gray-500',
  },
  zinc: {
    icon: 'bg-zinc-100 text-zinc-600',
    card: 'bg-zinc-50 border-zinc-200',
    border: 'border-zinc-200',
    title: 'text-zinc-600',
    value: 'text-zinc-800',
    secondary: 'text-zinc-500',
  },
  neutral: {
    icon: 'bg-neutral-100 text-neutral-600',
    card: 'bg-neutral-50 border-neutral-200',
    border: 'border-neutral-200',
    title: 'text-neutral-600',
    value: 'text-neutral-800',
    secondary: 'text-neutral-500',
  },
  stone: {
    icon: 'bg-stone-100 text-stone-600',
    card: 'bg-stone-50 border-stone-200',
    border: 'border-stone-200',
    title: 'text-stone-600',
    value: 'text-stone-800',
    secondary: 'text-stone-500',
  },
  red: {
    icon: 'bg-red-100 text-red-600',
    card: 'bg-red-50 border-red-200',
    border: 'border-red-200',
    title: 'text-red-700',
    value: 'text-red-800',
    secondary: 'text-red-600',
  },
  orange: {
    icon: 'bg-orange-100 text-orange-600',
    card: 'bg-orange-50 border-orange-200',
    border: 'border-orange-200',
    title: 'text-orange-700',
    value: 'text-orange-800',
    secondary: 'text-orange-600',
  },
  amber: {
    icon: 'bg-amber-100 text-amber-600',
    card: 'bg-amber-50 border-amber-200',
    border: 'border-amber-200',
    title: 'text-amber-700',
    value: 'text-amber-800',
    secondary: 'text-amber-600',
  },
  yellow: {
    icon: 'bg-yellow-100 text-yellow-600',
    card: 'bg-yellow-50 border-yellow-200',
    border: 'border-yellow-200',
    title: 'text-yellow-700',
    value: 'text-yellow-800',
    secondary: 'text-yellow-600',
  },
  lime: {
    icon: 'bg-lime-100 text-lime-600',
    card: 'bg-lime-50 border-lime-200',
    border: 'border-lime-200',
    title: 'text-lime-700',
    value: 'text-lime-800',
    secondary: 'text-lime-600',
  },
  green: {
    icon: 'bg-green-100 text-green-600',
    card: 'bg-green-50 border-green-200',
    border: 'border-green-200',
    title: 'text-green-700',
    value: 'text-green-800',
    secondary: 'text-green-600',
  },
  emerald: {
    icon: 'bg-emerald-100 text-emerald-600',
    card: 'bg-emerald-50 border-emerald-200',
    border: 'border-emerald-200',
    title: 'text-emerald-700',
    value: 'text-emerald-800',
    secondary: 'text-emerald-600',
  },
  teal: {
    icon: 'bg-teal-100 text-teal-600',
    card: 'bg-teal-50 border-teal-200',
    border: 'border-teal-200',
    title: 'text-teal-700',
    value: 'text-teal-800',
    secondary: 'text-teal-600',
  },
  cyan: {
    icon: 'bg-cyan-100 text-cyan-600',
    card: 'bg-cyan-50 border-cyan-200',
    border: 'border-cyan-200',
    title: 'text-cyan-700',
    value: 'text-cyan-800',
    secondary: 'text-cyan-600',
  },
  sky: {
    icon: 'bg-sky-100 text-sky-600',
    card: 'bg-sky-50 border-sky-200',
    border: 'border-sky-200',
    title: 'text-sky-700',
    value: 'text-sky-800',
    secondary: 'text-sky-600',
  },
  blue: {
    icon: 'bg-blue-100 text-blue-600',
    card: 'bg-blue-50 border-blue-200',
    border: 'border-blue-200',
    title: 'text-blue-700',
    value: 'text-blue-800',
    secondary: 'text-blue-600',
  },
  indigo: {
    icon: 'bg-indigo-100 text-indigo-600',
    card: 'bg-indigo-50 border-indigo-200',
    border: 'border-indigo-200',
    title: 'text-indigo-700',
    value: 'text-indigo-800',
    secondary: 'text-indigo-600',
  },
  violet: {
    icon: 'bg-violet-100 text-violet-600',
    card: 'bg-violet-50 border-violet-200',
    border: 'border-violet-200',
    title: 'text-violet-700',
    value: 'text-violet-800',
    secondary: 'text-violet-600',
  },
  purple: {
    icon: 'bg-purple-100 text-purple-600',
    card: 'bg-purple-50 border-purple-200',
    border: 'border-purple-200',
    title: 'text-purple-700',
    value: 'text-purple-800',
    secondary: 'text-purple-600',
  },
  fuchsia: {
    icon: 'bg-fuchsia-100 text-fuchsia-600',
    card: 'bg-fuchsia-50 border-fuchsia-200',
    border: 'border-fuchsia-200',
    title: 'text-fuchsia-700',
    value: 'text-fuchsia-800',
    secondary: 'text-fuchsia-600',
  },
  pink: {
    icon: 'bg-pink-100 text-pink-600',
    card: 'bg-pink-50 border-pink-200',
    border: 'border-pink-200',
    title: 'text-pink-700',
    value: 'text-pink-800',
    secondary: 'text-pink-600',
  },
  rose: {
    icon: 'bg-rose-100 text-rose-600',
    card: 'bg-rose-50 border-rose-200',
    border: 'border-rose-200',
    title: 'text-rose-700',
    value: 'text-rose-800',
    secondary: 'text-rose-600',
  },
};
