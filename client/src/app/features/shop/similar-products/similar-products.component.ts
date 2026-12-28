import { Component, OnInit, inject, input, signal } from '@angular/core';
import { ShopService } from '../../../core/services/shop.service';
import { Product } from '../../../shared/models/product';
import { ProductItemComponent } from '../product-item/product-item.component';

@Component({
  selector: 'app-similar-products',
  imports: [ProductItemComponent],
  templateUrl: './similar-products.component.html'
})
export class SimilarProductsComponent implements OnInit {
  private shopService = inject(ShopService);
  productId = input.required<number>();
  products = signal<Product[]>([]);

  ngOnInit() {
    this.shopService.getSimilarProducts(this.productId()).subscribe({
      next: products => this.products.set(products)
    });
  }
}
