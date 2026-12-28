import { formatDate } from '@angular/common';
import { Component, computed, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { catchError, EMPTY, map, of } from 'rxjs';
import { CheckoutService } from '../../core/services/checkout.service';
import { ShopService } from '../../core/services/shop.service';
import { ShopParams } from '../../shared/models/shopParams';
import { ProductItemComponent } from '../shop/product-item/product-item.component';

@Component({
  selector: 'app-home',
  imports: [ProductItemComponent, RouterLink],
  templateUrl: './home.component.html',
  styleUrl: './home.component.scss'
})
export class HomeComponent {
  private shopService = inject(ShopService);

  // Those with the most products come first
  categories = toSignal(this.shopService.startWithLast('categories', this.shopService.getCategories()).pipe(
    map(categories => categories.slice(0, 6)),
    catchError(() => EMPTY)
  ), { initialValue: [] });

  sale = toSignal(this.getProducts('home sale', { onSale: true }));
  newest = toSignal(this.getProducts('home newest', { sort: 'newest' }));

  rows = computed(() => [
    {
      id: 'sale', title: this.saleTitle(), products: this.sale() ?? [],
      link: { onSale: true }, linkText: 'See everything on sale'
    },
    {
      id: 'new', title: 'New in the shop', products: this.newest() ?? [],
      link: { sort: 'newest' }, linkText: 'See more new products'
    }
  ].filter(row => row.products.length > 0));

  private saleTitle = computed(() => {
    const days = new Set(this.sale()?.map(x => formatDate(x.saleEndsAt!, 'd MMMM', 'en-US')));
    return days.size === 1 ? `On sale until ${[...days][0]}` : 'On sale';
  });

  /** For example "1-2 weeks" */
  freeDelivery = toSignal(inject(CheckoutService).getDeliveryMethods().pipe(
    map(methods => methods.find(x => x.price === 0)?.deliveryTime.toLowerCase()),
    catchError(() => EMPTY)
  ));

  private getProducts(name: string, params: Partial<ShopParams>) {
    const products = this.shopService.getProducts(Object.assign(new ShopParams(), { pageSize: 4 }, params));

    return this.shopService.startWithLast(name, products.pipe(map(x => x.data))).pipe(catchError(() => of([])));
  }
}
