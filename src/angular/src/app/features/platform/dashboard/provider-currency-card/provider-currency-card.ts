import { Component, input } from '@angular/core';
import { CurrencyCardData, CurrencyStatusCard } from '../currency-status-card/currency-status-card';

export interface ProviderCurrencyData {
  name: string;
  icon: string;
  iconColor: string;
  currencies: CurrencyCardData[];
}

@Component({
  selector: 'app-provider-currency-card',
  imports: [CurrencyStatusCard],
  templateUrl: './provider-currency-card.html',
})
export class ProviderCurrencyCardComponent {
  data = input.required<ProviderCurrencyData>();
}
