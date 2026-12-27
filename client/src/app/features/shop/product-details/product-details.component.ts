import { ChangeDetectionStrategy, Component, OnInit, inject } from '@angular/core';
import { ShopService } from '../../../core/services/shop.service';
import { ActivatedRoute } from '@angular/router';
import { currentPrice, Product, ProductVariant } from '../../../shared/models/product';
import { CurrencyPipe, DatePipe, DecimalPipe } from '@angular/common';
import { MatButton, MatIconButton } from '@angular/material/button';
import { MatIcon } from '@angular/material/icon';
import { MatFormField, MatLabel } from '@angular/material/form-field';
import { MatInput } from '@angular/material/input';
import { MatOption, MatSelect } from '@angular/material/select';
import { MatDivider } from '@angular/material/divider';
import { CartService } from '../../../core/services/cart.service';
import { FormsModule } from '@angular/forms';
import { WishlistService } from '../../../core/services/wishlist.service';
import { ProductReviewsComponent } from '../product-reviews/product-reviews.component';
import { IsAdminDirective } from '../../../shared/directives/is-admin.directive';
import { MatDialog } from '@angular/material/dialog';
import { SaleFormComponent } from '../../admin/sale-form/sale-form.component';

@Component({
  selector: 'app-product-details',
  imports: [
    CurrencyPipe,
    DatePipe,
    DecimalPipe,
    IsAdminDirective,
    MatButton,
    MatIconButton,
    ProductReviewsComponent,
    MatIcon,
    MatFormField,
    MatInput,
    MatLabel,
    MatSelect,
    MatOption,
    MatDivider,
    FormsModule
  ],
  templateUrl: './product-details.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './product-details.component.scss'
})
export class ProductDetailsComponent implements OnInit {
  private shopService = inject(ShopService);
  private activatedRoute = inject(ActivatedRoute);
  private cartService = inject(CartService);
  private dialog = inject(MatDialog);
  wishlistService = inject(WishlistService);
  product?: Product;
  variant?: ProductVariant;
  sizes: string[] = [];
  colours: string[] = [];
  size = '';
  colour = '';
  quantityInCart = 0;
  quantity = 1;

  ngOnInit(): void {
    this.loadProduct();
  }

  loadProduct() {
    const id = this.activatedRoute.snapshot.paramMap.get('id');
    if (!id) return;
    this.shopService.getProduct(+id).subscribe({
      next: product => {
        this.product = product;
        this.sizes = [...new Set(product.variants.map(x => x.size))].filter(x => x);
        this.colours = [...new Set(product.variants.map(x => x.colour))].filter(x => x);
        if (this.sizes.length === 1 && product.variants.every(x => x.size)) this.size = this.sizes[0];
        if (this.colours.length === 1 && product.variants.every(x => x.colour)) this.colour = this.colours[0];
        this.onOptionChange();
      },
      error: error => console.log(error)
    })
  }

  onOptionChange() {
    this.variant = this.product?.variants.find(x => x.size === this.size && x.colour === this.colour);
    this.updateQuantityInCart();
  }

  get stock() {
    return this.variant?.quantityInStock ?? this.product?.quantityInStock ?? 0;
  }

  get price() {
    return this.product ? currentPrice(this.product, this.variant) : 0;
  }

  get regularPrice() {
    return this.variant?.price ?? this.product?.price ?? 0;
  }

  get maxQuantity() {
    return Math.min(this.stock, this.product?.saleLimit ?? Infinity);
  }

  manageSale() {
    this.dialog.open(SaleFormComponent, { width: '700px', data: this.product!.id }).afterClosed().subscribe({
      next: saved => {
        if (saved) this.loadProduct();
      }
    });
  }

  get hasUnselectedOptions() {
    return !!this.product?.variants.length && !this.variant;
  }

  get isUnavailableCombination() {
    return this.hasUnselectedOptions && (!this.sizes.length || !!this.size) && (!this.colours.length || !!this.colour);
  }

  updateCart() {
    if (!this.product) return;
    if (this.quantity > this.quantityInCart) {
      const itemsToAdd = this.quantity - this.quantityInCart;
      this.quantityInCart += itemsToAdd;
      this.cartService.addItemToCart(this.product, itemsToAdd, this.variant);
    } else {
      const itemsToRemove = this.quantityInCart - this.quantity;
      this.quantityInCart -= itemsToRemove;
      this.cartService.removeItemFromCart(this.product.id, itemsToRemove, this.variant?.id);
    }
  }

  updateQuantityInCart() {
    this.quantityInCart = this.cartService.cart()?.items
      .find(x => this.cartService.isSame(x, this.product!.id, this.variant?.id))?.quantity || 0;
    this.quantity = this.quantityInCart || 1;
  }

  canUpdateCart() {
    if (!this.product || this.hasUnselectedOptions || !Number.isInteger(this.quantity) || this.quantity < 0) return false;
    // Lowering the quantity must stay possible when the stock has dropped below it
    return this.quantity < this.quantityInCart ||
      (this.quantity > this.quantityInCart && this.quantity <= this.maxQuantity);
  }

  getButtonText() {
    return this.quantityInCart > 0 ? 'Update cart' : 'Add to cart'
  }
}
