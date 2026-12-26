import { computed, inject, Injectable, signal } from '@angular/core';
import { environment } from '../../../environments/environment';
import { HttpClient } from '@angular/common/http';
import { Cart, CartItem, Coupon } from '../../shared/models/cart';
import { currentPrice, Product, ProductVariant } from '../../shared/models/product';
import { TaxService } from './tax.service';
import { firstValueFrom, map, tap } from 'rxjs';
import { DeliveryMethod } from '../../shared/models/deliveryMethod';

@Injectable({
  providedIn: 'root'
})
export class CartService {
  baseUrl = environment.apiUrl;
  private http = inject(HttpClient);
  private taxService = inject(TaxService);
  cart = signal<Cart | null>(null);
  itemCount = computed(() => {
    return this.cart()?.items.reduce((sum, item) => sum + item.quantity, 0)
  });
  selectedDelivery = signal<DeliveryMethod | null>(null);
  totals = computed(() => {
    const cart = this.cart();
    const delivery = this.selectedDelivery();

    if (!cart) return null;
    const subtotal = cart.items.reduce((sum, item) => sum + item.price * item.quantity, 0);
    
    let discountValue = 0;

    if (cart.coupon) {
      if (cart.coupon.amountOff) {
        discountValue = cart.coupon.amountOff;
      } else if (cart.coupon.percentOff) {
        discountValue = Math.round(subtotal * cart.coupon.percentOff) / 100;
      }
      discountValue = Math.min(discountValue, subtotal);
    }
    
    const shipping = delivery ? delivery.price : 0;
    const beforeTax = subtotal + shipping - discountValue;
    const countryTax = this.taxService.getTax(cart.country);
    const tax = this.taxService.calculate(beforeTax, countryTax);

    return {
      subtotal,
      shipping,
      discount: discountValue,
      tax,
      countryTax,
      total: countryTax?.pricesIncludeTax === false ? beforeTax + tax : beforeTax
    }
  })

  getCart(id: string) {
    return this.http.get<Cart>(this.baseUrl + 'cart?id=' + id).pipe(
      map(cart => {
        this.cart.set(cart);
        return cart;
      })
    )
  }

  setCart(cart: Cart) {
    return this.http.post<Cart>(this.baseUrl + 'cart', cart).pipe(
      tap(cart => {
        this.cart.set(cart)
      })
    )
  }

  applyDiscount(code: string) {
    return this.http.get<Coupon>(this.baseUrl + 'coupons/' + code);
  }

  async addItemToCart(item: CartItem | Product, quantity = 1, variant?: ProductVariant) {
    const cart = this.cart() ?? this.createCart();
    if (this.isProduct(item)) {
      item = this.mapProductToCartItem(item, variant);
    }
    cart.items = this.addOrUpdateItem(cart.items, item, quantity);
    await firstValueFrom(this.setCart(cart));
  }

  async setCountry(country: string) {
    const cart = this.cart();
    if (!cart || cart.country === country) return;
    await firstValueFrom(this.setCart({...cart, country}));
  }

  async removeItemFromCart(productId: number, quantity = 1, variantId?: number) {
    const cart = this.cart();
    if (!cart) return;
    const index = cart.items.findIndex(x => this.isSame(x, productId, variantId));
    if (index !== -1) {
      if (cart.items[index].quantity > quantity) {
        cart.items[index].quantity -= quantity;
      } else {
        cart.items.splice(index, 1);
      }
      if (cart.items.length === 0) {
        this.deleteCart();
      } else {
        await firstValueFrom(this.setCart(cart));
      }
    }
  }

  deleteCart() {
    this.http.delete(this.baseUrl  + 'cart?id=' + this.cart()?.id).subscribe({
      next: () => {
        localStorage.removeItem('cart_id');
        this.cart.set(null);
      }
    })
  }

  private addOrUpdateItem(items: CartItem[], item: CartItem, quantity: number): CartItem[] {
    const index = items.findIndex(x => this.isSame(x, item.productId, item.variantId));
    if (index === -1) {
      item.quantity = quantity;
      items.push(item);
    } else {
      items[index].quantity += quantity
    }
    return items;
  }

  // The server sends null for "no variant", new items have undefined
  isSame(item: CartItem, productId: number, variantId?: number | null) {
    return item.productId === productId && (item.variantId ?? null) === (variantId ?? null);
  }

  private mapProductToCartItem(item: Product, variant?: ProductVariant): CartItem {
    return {
      productId: item.id,
      variantId: variant?.id,
      variantName: variant?.name,
      productName: item.name,
      price: currentPrice(item, variant),
      quantity: 0,
      pictureUrl: item.pictureUrl,
      brand: item.brand,
      type: item.type
    }
  }

  private isProduct(item: CartItem | Product): item is Product {
    return (item as Product).id !== undefined;
  }

  private createCart(): Cart {
    const cart = new Cart();
    localStorage.setItem('cart_id', cart.id);
    return cart;
  }

}
