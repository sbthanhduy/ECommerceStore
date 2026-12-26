import { HttpClient } from '@angular/common/http';
import { inject, Injectable, signal } from '@angular/core';
import { tap } from 'rxjs';
import { environment } from '../../../environments/environment';
import { CountryTax, TaxInfo } from '../../shared/models/tax';

@Injectable({
  providedIn: 'root'
})
export class TaxService {
  private http = inject(HttpClient);
  private info = signal<TaxInfo | null>(null);

  load() {
    return this.http.get<TaxInfo>(environment.apiUrl + 'tax').pipe(
      tap(info => this.info.set(info))
    );
  }

  /** The countries we sell to */
  get countries() {
    return this.info()?.countries.map(x => x.country) ?? [];
  }

  getTax(country?: string | null): CountryTax | undefined {
    const info = this.info();
    return info?.countries.find(x => x.country === (country ?? info.defaultCountry));
  }

  /** For display; the server does the same calculation for the actual charge */
  calculate(amount: number, tax?: CountryTax) {
    if (!tax) return 0;
    const divisor = tax.pricesIncludeTax ? 100 + tax.ratePercent : 100;
    return Math.round(amount * 100 * tax.ratePercent / divisor) / 100;
  }
}
