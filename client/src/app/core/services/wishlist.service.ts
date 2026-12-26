import { HttpClient } from '@angular/common/http';
import { computed, effect, inject, Injectable, signal } from '@angular/core';
import { Router } from '@angular/router';
import { environment } from '../../../environments/environment';
import { Product } from '../../shared/models/product';
import { AccountService } from './account.service';

@Injectable({
  providedIn: 'root'
})
export class WishlistService {
  private baseUrl = environment.apiUrl + 'wishlist';
  private http = inject(HttpClient);
  private router = inject(Router);
  private accountService = inject(AccountService);
  private email = computed(() => this.accountService.currentUser()?.email);
  products = signal<Product[]>([]);
  private ids = computed(() => new Set(this.products().map(x => x.id)));

  constructor() {
    // Follows login and logout
    effect(() => {
      if (this.email()) this.load();
      else this.products.set([]);
    }, { allowSignalWrites: true });
  }

  has(product: Product) {
    return this.ids().has(product.id);
  }

  toggle(product: Product) {
    if (!this.email()) {
      this.router.navigate(['/account/login'], { queryParams: { returnUrl: this.router.url } });
      return;
    }

    const url = `${this.baseUrl}/${product.id}`;

    if (this.has(product)) {
      this.http.delete(url).subscribe({
        next: () => this.products.update(list => list.filter(x => x.id !== product.id))
      });
    } else {
      this.http.put(url, {}).subscribe({
        next: () => this.products.update(list => [product, ...list.filter(x => x.id !== product.id)])
      });
    }
  }

  private load() {
    this.http.get<Product[]>(this.baseUrl).subscribe({
      next: products => this.products.set(products)
    });
  }
}
