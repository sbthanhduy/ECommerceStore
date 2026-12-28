import {HttpClient, HttpContext, HttpParams} from '@angular/common/http';
import {inject, Injectable, signal} from '@angular/core';
import {Params, Router} from '@angular/router';
import {Observable, startWith, tap} from 'rxjs';
import {Pagination} from '../../shared/models/pagination';
import {Category, Product, ProductDetails} from '../../shared/models/product';
import {ProductReviews} from '../../shared/models/review';
import {ShopParams} from '../../shared/models/shopParams';
import {environment} from '../../../environments/environment';
import {HANDLES_ERRORS} from '../interceptors/error.interceptor';

@Injectable({
  providedIn: 'root'
})
export class ShopService {
  baseUrl = environment.apiUrl;
  types = signal<string[]>([]);
  brands = signal<string[]>([]);
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly lastResults = new Map<string, unknown>();

  /**
   * First gives the result of the last time, if there is one. Going back to a page is then immediate, so the browser
   * can scroll to the place where the customer was.
   */
  startWithLast<T>(name: string, request: Observable<T>) {
    const result = request.pipe(tap(x => this.lastResults.set(name, x)));

    return this.lastResults.has(name) ? result.pipe(startWith(this.lastResults.get(name) as T)) : result;
  }

  /** Changes the address of the shop page, for example { types: ['Bags'] }. */
  filter(change: Params) {
    return this.router.navigate([], {
      queryParams: {...change, page: null}, queryParamsHandling: 'merge', scroll: 'manual'
    });
  }

  getProducts(shopParams: ShopParams) {
    let params = new HttpParams();

    if (shopParams.brands.length > 0) {
      params = params.append('brands', shopParams.brands.join(','));
    }

    if (shopParams.types.length > 0) {
      params = params.append('types', shopParams.types.join(','));
    }

    if (shopParams.onSale) {
      params = params.append('onSale', true);
    }

    if (shopParams.sort) {
      params = params.append('sort', shopParams.sort);
    }

    if (shopParams.search) {
      params = params.append('search', shopParams.search);
    }

    params = params.append('pageSize', shopParams.pageSize);
    params = params.append('pageIndex', shopParams.pageNumber);

    return this.http.get<Pagination<Product>>(this.baseUrl + 'products', {params});
  }

  getProduct(id: number) {
    return this.http.get<ProductDetails>(this.baseUrl + 'products/' + id);
  }

  getSimilarProducts(id: number) {
    return this.http.get<Product[]>(`${this.baseUrl}products/${id}/similar`);
  }

  getCategories() {
    return this.http.get<Category[]>(this.baseUrl + 'products/categories');
  }

  getBrands() {
    if (this.brands().length > 0) return;
    this.http.get<string[]>(this.baseUrl + 'products/brands').subscribe({
      next: response => this.brands.set(response.sort()),
    })
  }

  getTypes() {
    if (this.types().length > 0) return;
    this.http.get<string[]>(this.baseUrl + 'products/types').subscribe({
      next: response => this.types.set(response.sort()),
    })
  }

  // Brands and types are loaded once; a changed product can add or remove one
  resetFilters() {
    this.brands.set([]);
    this.types.set([]);
  }

  getReviews(productId: number, pageIndex: number) {
    return this.http.get<ProductReviews>(`${this.baseUrl}products/${productId}/reviews`, {params: {pageIndex}});
  }

  saveReview(productId: number, rating: number, comment: string) {
    return this.http.put(`${this.baseUrl}products/${productId}/reviews`, {rating, comment});
  }

  deleteReview(productId: number, id: number) {
    return this.http.delete(`${this.baseUrl}products/${productId}/reviews/${id}`);
  }

  /** Products that match the meaning of the text. The shop also works without this, so errors are up to the caller. */
  getProductsSemantic(query: string) {
    return this.http.post<Pagination<Product>>(this.baseUrl + "rag", {searchText: query},
      {context: new HttpContext().set(HANDLES_ERRORS, true)})
  }

  getAiSummary(id: number) {
    return this.http.get<string[]>(this.baseUrl + "rag/summaries/" + id);
  }
}
