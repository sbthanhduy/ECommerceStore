import { Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatDialog } from '@angular/material/dialog';
import { MatIcon } from '@angular/material/icon';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { catchError, EMPTY, map, Observable, of, switchMap, tap } from 'rxjs';
import { ShopService } from '../../core/services/shop.service';
import { EmptyStateComponent } from '../../shared/components/empty-state/empty-state.component';
import { Pagination } from '../../shared/models/pagination';
import { Product } from '../../shared/models/product';
import { ShopParams } from '../../shared/models/shopParams';
import { FiltersDialogComponent } from './filters-dialog/filters-dialog.component';
import { ProductItemComponent } from './product-item/product-item.component';
import { ShopFiltersComponent } from './shop-filters/shop-filters.component';

type Results = {
  products: Pagination<Product>;
  // Products that match the meaning of the search, not its words
  closest: boolean;
}

@Component({
  selector: 'app-shop',
  imports: [EmptyStateComponent, MatIcon, ProductItemComponent, RouterLink, ShopFiltersComponent],
  templateUrl: './shop.component.html',
  styleUrl: './shop.component.scss'
})
export class ShopComponent {
  shopService = inject(ShopService);
  router = inject(Router);
  private dialog = inject(MatDialog);
  sortOptions = [
    { name: 'Name, A to Z', value: 'name' },
    { name: 'Newest first', value: 'newest' },
    { name: 'Lowest price first', value: 'priceAsc' },
    { name: 'Highest price first', value: 'priceDesc' }
  ];
  params = signal(new ShopParams());
  results = signal<Results | undefined>(undefined);
  loading = signal(false);
  count = computed(() => this.results()?.products.count ?? 0);

  title = computed(() => {
    const { search, onSale, types } = this.params();
    if (search) return `Results for “${search}”`;
    if (onSale) return 'On sale';
    return types.length === 1 ? types[0] : 'All products';
  });

  summary = computed(() => {
    const results = this.results();
    if (!results) return '';
    if (results.closest && this.count() > 0)
      return this.params().similar ? 'The closest matches' : 'Nothing has this name, so these are the closest matches';
    return this.count() === 1 ? '1 product' : `${this.count()} products`;
  });

  emptyMessage = computed(() => this.params().onSale && !this.params().search
    ? 'Nothing is on sale here at the moment' : 'No products found');

  chips = computed(() => {
    const { onSale, types, brands } = this.params();
    return [
      ...(onSale ? [{ name: 'On sale', remove: { onSale: null } }] : []),
      ...types.map(name => ({ name, remove: { types: types.filter(x => x !== name) } })),
      ...brands.map(name => ({ name, remove: { brands: brands.filter(x => x !== name) } }))
    ];
  });

  /** The first, the last and those around the current one */
  pages = computed(() => {
    const last = Math.ceil(this.count() / this.params().pageSize), current = this.params().pageNumber;
    return this.results()?.closest ? [] : Array.from({ length: last }, (_, i) => i + 1)
      .filter(page => page === 1 || page === last || Math.abs(page - current) <= 1);
  });

  constructor() {
    this.shopService.getBrands();
    this.shopService.getTypes();

    inject(ActivatedRoute).queryParamMap.pipe(
      map(ShopParams.fromUrl),
      tap(params => {
        this.params.set(params);
        this.loading.set(true);
      }),
      switchMap(params => this.shopService.startWithLast(JSON.stringify(params), this.load(params))
        .pipe(catchError(() => EMPTY))),
      takeUntilDestroyed()
    ).subscribe(results => {
      this.results.set(results);
      this.loading.set(false);
    });
  }

  private load(params: ShopParams): Observable<Results> {
    const closest = this.shopService.getProductsSemantic(params.search).pipe(
      map(products => ({ products, closest: true })),
      catchError(() => of({ products: { pageIndex: 1, pageSize: 0, count: 0, data: [] }, closest: true }))
    );

    if (params.similar) return closest;

    return this.shopService.getProducts(params).pipe(
      map(products => ({ products, closest: false })),
      switchMap(byName => byName.products.count === 0 && params.search && !params.hasFilters
        ? closest.pipe(map(results => results.products.count > 0 ? results : byName)) : of(byName))
    );
  }

  openFilters() {
    this.dialog.open(FiltersDialogComponent, {
      data: this.count, panelClass: 'side-dialog', position: { right: '0' },
      width: '420px', maxWidth: '100vw', height: '100dvh', maxHeight: '100dvh'
    });
  }
}
