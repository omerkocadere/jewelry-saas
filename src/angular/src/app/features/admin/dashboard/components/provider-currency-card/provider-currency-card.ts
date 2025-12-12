import { Component, input } from '@angular/core';
import { CurrencyStatusCard } from '../currency-status-card/currency-status-card';

export interface ProviderCurrencyData {
  name: string;
  icon: string;
  iconColor: string;
  currencies: any[];
  // Optional layout hint for parent grid - number of columns to span on lg screens
  colSpan?: number;
}

@Component({
  selector: 'app-provider-currency-card',
  imports: [CurrencyStatusCard],
  templateUrl: './provider-currency-card.html',
})
export class ProviderCurrencyCardComponent {
  data = input.required<ProviderCurrencyData>();
}
