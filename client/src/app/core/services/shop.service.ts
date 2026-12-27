import {HttpClient, HttpParams} from '@angular/common/http';
import {inject, Injectable} from '@angular/core';
import {Pagination} from '../../shared/models/pagination';
import {Product, ProductDetails} from '../../shared/models/product';
import {ProductReviews} from '../../shared/models/review';
import {ShopParams} from '../../shared/models/shopParams';
import {environment} from '../../../environments/environment';

@Injectable({
  providedIn: 'root'
})
export class ShopService {
  baseUrl = environment.apiUrl;
  types: string[] = [];
  brands: string[] = [];
  private readonly http = inject(HttpClient);

  getProducts(shopParams: ShopParams) {
    let params = new HttpParams();

    if (shopParams.brands.length > 0) {
      params = params.append('brands', shopParams.brands.join(','));
    }

    if (shopParams.types.length > 0) {
      params = params.append('types', shopParams.types.join(','));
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

  getBrands() {
    if (this.brands.length > 0) return;
    return this.http.get<string[]>(this.baseUrl + 'products/brands').subscribe({
      next: response => this.brands = response,
    })
  }

  getTypes() {
    if (this.types.length > 0) return;
    return this.http.get<string[]>(this.baseUrl + 'products/types').subscribe({
      next: response => this.types = response,
    })
  }

  // Brands and types are loaded once; a changed product can add or remove one
  resetFilters() {
    this.brands = [];
    this.types = [];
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

  getProductsSemantic(query: string) {
    return this.http.post<Pagination<Product>>(this.baseUrl + "rag", {searchText: query})
  }

  getAiSummary(id: number) {
    return this.http.get<string[]>(this.baseUrl + "rag/summaries/" + id);
  }
}
