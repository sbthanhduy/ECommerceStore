import { CurrencyPipe } from '@angular/common';
import { Component, OnInit, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ShopService } from '../../../core/services/shop.service';
import { currentPrice, hasPriceRange, Product } from '../../../shared/models/product';

@Component({
  selector: 'app-similar-products',
  imports: [CurrencyPipe, RouterLink],
  templateUrl: './similar-products.component.html'
})
export class SimilarProductsComponent implements OnInit {
  private shopService = inject(ShopService);
  productId = input.required<number>();
  products = signal<Product[]>([]);
  currentPrice = currentPrice;
  hasPriceRange = hasPriceRange;

  ngOnInit() {
    this.shopService.getSimilarProducts(this.productId()).subscribe({
      next: products => this.products.set(products)
    });
  }
}
