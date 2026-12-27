import { ChangeDetectionStrategy, Component, DestroyRef, ElementRef, OnInit, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { CurrencyPipe, DatePipe, DecimalPipe, LowerCasePipe } from '@angular/common';
import { MatDialog } from '@angular/material/dialog';
import { MatIcon } from '@angular/material/icon';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { switchMap } from 'rxjs';
import { CartService } from '../../../core/services/cart.service';
import { CheckoutService } from '../../../core/services/checkout.service';
import { ShopService } from '../../../core/services/shop.service';
import { TaxService } from '../../../core/services/tax.service';
import { WishlistService } from '../../../core/services/wishlist.service';
import { IsAdminDirective } from '../../../shared/directives/is-admin.directive';
import { DeliveryMethod } from '../../../shared/models/deliveryMethod';
import { currentPrice, hasPriceRange, ProductDetails, ProductVariant } from '../../../shared/models/product';
import { SaleFormComponent } from '../../admin/sale-form/sale-form.component';
import { ProductGalleryComponent } from '../product-gallery/product-gallery.component';
import { ProductReviewsComponent } from '../product-reviews/product-reviews.component';
import { SimilarProductsComponent } from '../similar-products/similar-products.component';

type OptionName = 'size' | 'colour';

type OptionGroup = {
  name: OptionName;
  options: Option[];
  // The other groups only cross out what is sold out, so that the page doesn't jump after a choice
  hasPrices: boolean;
}

type Option = {
  value: string;
  soldOut: boolean;
  note?: string;
  price?: number;
  // Only when the browser knows a colour with this name
  dot?: string;
}

@Component({
  selector: 'app-product-details',
  imports: [
    CurrencyPipe,
    DatePipe,
    DecimalPipe,
    IsAdminDirective,
    LowerCasePipe,
    MatIcon,
    ProductGalleryComponent,
    ProductReviewsComponent,
    RouterLink,
    SimilarProductsComponent
  ],
  templateUrl: './product-details.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './product-details.component.scss'
})
export class ProductDetailsComponent implements OnInit {
  private shopService = inject(ShopService);
  private activatedRoute = inject(ActivatedRoute);
  private cartService = inject(CartService);
  private checkoutService = inject(CheckoutService);
  private taxService = inject(TaxService);
  private dialog = inject(MatDialog);
  private destroyRef = inject(DestroyRef);
  private page = inject<ElementRef<HTMLElement>>(ElementRef);
  wishlistService = inject(WishlistService);
  product?: ProductDetails;
  variant?: ProductVariant;
  chosen: Record<OptionName, string> = { size: '', colour: '' };
  groups: OptionGroup[] = [];
  askedFor?: OptionName;
  delivery?: { cheapest: DeliveryMethod, fastest: DeliveryMethod };
  quantity = 1;
  adding = false;

  ngOnInit(): void {
    // A similar product opens in the same page, only with another id
    this.activatedRoute.paramMap.pipe(
      switchMap(params => {
        this.product = undefined;
        window.scrollTo(0, 0);
        return this.shopService.getProduct(+params.get('id')!);
      }),
      takeUntilDestroyed(this.destroyRef)
    ).subscribe({
      next: product => {
        this.chosen = { size: '', colour: '' };
        this.quantity = 1;
        this.showProduct(product);
      },
      error: error => console.log(error)
    });

    this.checkoutService.getDeliveryMethods().subscribe({
      next: methods => {
        // The most expensive one comes first
        if (methods.length > 0) this.delivery = { cheapest: methods[methods.length - 1], fastest: methods[0] };
      }
    });
  }

  private showProduct(product: ProductDetails) {
    this.product = product;

    for (const name of ['size', 'colour'] as const) {
      const values = this.valuesOf(name);
      if (values.length === 1 && product.variants.every(x => x[name])) this.chosen[name] = values[0];
    }

    this.onOptionChange();
  }

  choose(name: OptionName, value: string) {
    this.chosen[name] = value;
    this.onOptionChange();
  }

  private onOptionChange() {
    this.variant = this.product?.variants
      .find(x => x.size === this.chosen.size && x.colour === this.chosen.colour);
    this.askedFor = undefined;
    // The price is the same for all colours of a size, or nearly always
    this.groups = (['size', 'colour'] as const)
      .filter(name => this.valuesOf(name).length > 0)
      .map((name, i) => {
        const hasPrices = i === 0 && hasPriceRange(this.product!);
        return { name, hasPrices, options: this.optionsOf(name, hasPrices) };
      });
    this.checkQuantity();
  }

  private valuesOf(name: OptionName) {
    return [...new Set(this.product!.variants.map(x => x[name]))].filter(x => x);
  }

  private optionsOf(name: OptionName, hasPrices: boolean): Option[] {
    const product = this.product!;
    const other = name === 'size' ? 'colour' : 'size';

    return this.valuesOf(name).map(value => {
      const variants = product.variants
        .filter(x => x[name] === value && (!this.chosen[other] || x[other] === this.chosen[other]));
      const soldOut = variants.every(x => x.quantityInStock < 1);
      const cssColour = value.replaceAll(' ', '').toLowerCase();

      return {
        value,
        soldOut,
        note: variants.length === 0 ? 'Not available' : soldOut ? 'Sold out' : undefined,
        price: hasPrices && !soldOut ? Math.min(...variants.map(x => currentPrice(product, x))) : undefined,
        dot: name === 'colour' && CSS.supports('color', cssColour) ? cssColour : undefined
      };
    });
  }

  get tax() {
    return this.taxService.getTax(this.cartService.cart()?.country);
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

  get isLowestPrice() {
    return this.hasUnselectedOptions && hasPriceRange(this.product!);
  }

  get hasUnselectedOptions() {
    return !!this.product?.variants.length && !this.variant;
  }

  get isUnavailableCombination() {
    return this.hasUnselectedOptions && this.groups.every(x => this.chosen[x.name]);
  }

  private get itemsInCart() {
    return this.cartService.cart()?.items.filter(x => x.productId === this.product?.id) ?? [];
  }

  /** All sizes and colours of this product together */
  get quantityInCart() {
    return this.itemsInCart.reduce((sum, x) => sum + x.quantity, 0);
  }

  /** How many more the customer can add */
  get available() {
    const sameItem = this.itemsInCart.find(x => this.cartService.isSame(x, this.product!.id, this.variant?.id));

    return Math.max(0, Math.min(this.stock - (sameItem?.quantity ?? 0),
      (this.product?.saleLimit ?? Infinity) - this.quantityInCart));
  }

  get stockText() {
    if (this.isUnavailableCombination) return 'Not available in this combination';
    if (this.stock < 1) return 'Out of stock';
    if (this.hasUnselectedOptions) return '';
    return this.stock <= 5 ? `Only ${this.stock} left` : 'In stock';
  }

  get buttonText() {
    if (this.isUnavailableCombination) return 'Not available';
    if (this.stock < 1) return 'Out of stock';
    if (this.hasUnselectedOptions)
      return 'Choose ' + this.groups.filter(x => !this.chosen[x.name]).map(x => x.name).join(' and ');
    return this.available < 1 ? 'Limit reached' : 'Add to cart';
  }

  get canPressButton() {
    return !this.adding && !this.isUnavailableCombination && this.stock > 0
      && (this.hasUnselectedOptions || this.available > 0);
  }

  typeQuantity(input: HTMLInputElement) {
    this.quantity = input.valueAsNumber;
    this.checkQuantity();
    // Angular leaves the text as it is when the quantity ends up the same as before
    input.value = String(this.quantity);
  }

  private checkQuantity() {
    this.quantity = Math.max(1, Math.min(Math.round(this.quantity) || 1, this.available));
  }

  async addToCart() {
    if (this.hasUnselectedOptions) {
      this.askForOption();
      return;
    }

    this.checkQuantity();
    this.adding = true;

    try {
      await this.cartService.addItemToCart(this.product!, this.quantity, this.variant);
      this.quantity = 1;
    } finally {
      this.adding = false;
    }
  }

  // On a phone the button is always visible, but the sizes and colours can be somewhere else on the page
  private askForOption() {
    this.askedFor = this.groups.find(x => !this.chosen[x.name])?.name;
    const option = this.page.nativeElement.querySelector<HTMLInputElement>(`input[name="${this.askedFor}"]`);
    option?.focus({ preventScroll: true });
    option?.closest('fieldset')?.scrollIntoView({ block: 'center' });
  }

  manageSale() {
    this.dialog.open(SaleFormComponent, { width: '700px', data: this.product!.id }).afterClosed().subscribe({
      next: saved => {
        if (saved) this.shopService.getProduct(this.product!.id).subscribe(product => this.showProduct(product));
      }
    });
  }
}
