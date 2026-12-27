import { ChangeDetectionStrategy, Component, Input, inject } from '@angular/core';
import { currentPrice, Product } from '../../../shared/models/product';
import { MatCard, MatCardActions, MatCardContent } from '@angular/material/card';
import { MatIcon } from '@angular/material/icon';
import { CurrencyPipe } from '@angular/common';
import { MatButton, MatIconButton } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { CartService } from '../../../core/services/cart.service';
import { WishlistService } from '../../../core/services/wishlist.service';

@Component({
  selector: 'app-product-item',
  imports: [
    MatCard,
    MatCardContent,
    MatCardActions,
    MatIcon,
    CurrencyPipe,
    MatButton,
    MatIconButton,
    RouterLink
  ],
  templateUrl: './product-item.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './product-item.component.scss'
})
export class ProductItemComponent {
  @Input() product?: Product;

  get price() {
    return this.product ? currentPrice(this.product) : 0;
  }

  get hasPriceRange() {
    return this.product?.variants.some(x => currentPrice(this.product!, x) !== this.price);
  }

  cartService = inject(CartService);
  wishlistService = inject(WishlistService);
}
