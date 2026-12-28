import { CurrencyPipe } from '@angular/common';
import { Component, computed, inject, input, signal } from '@angular/core';
import { MatIcon } from '@angular/material/icon';
import { MatTooltip } from '@angular/material/tooltip';
import { Router, RouterLink } from '@angular/router';
import { CartService } from '../../../core/services/cart.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { WishlistService } from '../../../core/services/wishlist.service';
import { currentPrice, hasPriceRange, Product } from '../../../shared/models/product';

@Component({
  selector: 'app-product-item',
  imports: [CurrencyPipe, MatIcon, MatTooltip, RouterLink],
  templateUrl: './product-item.component.html',
  styleUrl: './product-item.component.scss'
})
export class ProductItemComponent {
  private cartService = inject(CartService);
  private router = inject(Router);
  private snack = inject(SnackbarService);
  wishlistService = inject(WishlistService);
  product = input.required<Product>();
  /** Whether customers can put it on their wishlist or in the cart from here. */
  buttons = input(true);
  adding = signal(false);
  price = computed(() => currentPrice(this.product()));
  hasPriceRange = computed(() => hasPriceRange(this.product()));
  soldOut = computed(() => this.product().quantityInStock < 1);

  /** For example "3 sizes, 2 colours" */
  options = computed(() => (['size', 'colour'] as const).flatMap(name => {
    const count = new Set(this.product().variants.map(x => x[name]).filter(x => x)).size;
    return count > 1 ? [`${count} ${name}s`] : [];
  }).join(', '));

  async addToCart() {
    const product = this.product();
    const inCart = this.cartService.cart()?.items.find(x => x.productId === product.id)?.quantity ?? 0;

    if (inCart >= Math.min(product.quantityInStock, product.saleLimit ?? Infinity)) {
      this.snack.error(`You already have the most you can buy of ${product.name} in your cart`);
      return;
    }

    this.adding.set(true);

    try {
      await this.cartService.addItemToCart(product);
      this.snack.success(`${product.name} is in your cart`, 'View cart').onAction()
        .subscribe(() => this.router.navigateByUrl('/cart'));
    } finally {
      this.adding.set(false);
    }
  }
}
