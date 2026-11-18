import { NgTemplateOutlet } from '@angular/common';
import { Component, input, output } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { injectT } from '@core/i18n';
import { Checkbox } from 'primeng/checkbox';
import { TableModule } from 'primeng/table';
import { Tag } from 'primeng/tag';
import type { TagSeverity } from 'primeng/types/tag';
import { CARRIER_TAG_PT } from '../dhl-labels';

/** One cell that may say how it reads against DHL: a tag with its colour and icon, or — with no severity — plain text. */
export interface MatchCell {
  text: string;
  /** The field and its verdict in words: the tag's tooltip and its label for a screen reader. */
  hint?: string;
  severity?: TagSeverity;
  icon?: string;
}

/** A line under the order's number: where it stands, or why it cannot be ticked. */
export interface MatchNote {
  text: string;
  warn: boolean;
}

/**
 * What one table row says — an offer of the server's ranking (one order, or one customer's several in one box) or an
 * order the search found — in the same columns, so that the two lists read alike. `source` is what the row stands for,
 * handed back when it is toggled.
 */
export interface MatchRow<T> {
  source: T;
  key: string;
  checked: boolean;
  /** Held while the tie is saved or its remainder is read, and for an order another parcel holds. */
  disabled: boolean;
  /** Drawn dim: an order that belongs to another parcel. */
  muted: boolean;
  /** "#2841" or "#2841 + #2856". */
  numbers: string;
  notes: readonly MatchNote[];
  name: MatchCell;
  city: MatchCell;
  date: string;
  payment: string;
  amount: MatchCell;
}

/**
 * The orders to choose from, as a table on the desk: a tick, the order, who it is for, where, when, how it is paid and
 * what it costs — each in its own column, fixed, so that the offers and the search results stand under one another.
 * The whole row ticks; the checkbox is the control the keyboard and a screen reader reach.
 */
@Component({
  selector: 'app-dhl-match-table',
  imports: [Checkbox, FormsModule, NgTemplateOutlet, TableModule, Tag],
  templateUrl: './dhl-match-table.html',
  host: { class: 'block' },
})
export class DhlMatchTable<T> {
  protected readonly t = injectT();
  protected readonly tagPt = CARRIER_TAG_PT.wrap;

  readonly rows = input.required<MatchRow<T>[]>();
  /** What the table lists, for a screen reader: "Öneriler", "Arama sonuçları". */
  readonly label = input.required<string>();
  /** A row ticked or let go of. */
  readonly toggled = output<T>();

  protected toggle(row: MatchRow<T>): void {
    if (!row.disabled) this.toggled.emit(row.source);
  }
}
