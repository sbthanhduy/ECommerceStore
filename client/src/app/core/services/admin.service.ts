import { inject, Injectable } from '@angular/core';
import { environment } from '../../../environments/environment';
import { HttpClient, HttpParams } from '@angular/common/http';
import { OrderParams } from '../../shared/models/orderParams';
import { Pagination } from '../../shared/models/pagination';
import { Order } from '../../shared/models/order';
import { ProductMedia } from '../../shared/models/product';
import { Sale, SaleToSave } from '../../shared/models/sale';

@Injectable({
  providedIn: 'root'
})
export class AdminService {
  baseUrl = environment.apiUrl;
  private http = inject(HttpClient);

  getOrders(orderParams: OrderParams) {
    let params = new HttpParams();
    if (orderParams.filter && orderParams.filter !== 'All') {
      params = params.append('status', orderParams.filter);
    }
    params = params.append('pageIndex', orderParams.pageNumber);
    params = params.append('pageSize', orderParams.pageSize);
    return this.http.get<Pagination<Order>>(this.baseUrl + 'admin/orders', {params});
  }

  getOrder(id: number) {
    return this.http.get<Order>(this.baseUrl + 'admin/orders/' + id);
  }

  refundOrder(id: number, amount: number | null = null, restock = false) {
    return this.http.post<Order>(this.baseUrl + 'admin/orders/refund/' + id, {amount, restock});
  }

  shipOrder(id: number, carrier: string, trackingNumber: string) {
    return this.http.post<Order>(`${this.baseUrl}admin/orders/${id}/ship`, {carrier, trackingNumber});
  }

  markDelivered(id: number) {
    return this.http.post<Order>(`${this.baseUrl}admin/orders/${id}/deliver`, {});
  }

  saveProduct(product: FormData, id?: number) {
    return id
      ? this.http.put(this.baseUrl + 'products/' + id, product)
      : this.http.post(this.baseUrl + 'products', product);
  }

  /** Pictures and videos are uploaded first, and then saved with their product */
  uploadMedia(file: File) {
    const data = new FormData();
    data.append('file', file);
    return this.http.post<ProductMedia>(this.baseUrl + 'products/media', data,
      {reportProgress: true, observe: 'events'});
  }

  addYouTubeVideo(url: string) {
    return this.http.post<ProductMedia>(this.baseUrl + 'products/media/youtube', {url});
  }

  deleteProduct(id: number) {
    return this.http.delete(this.baseUrl + 'products/' + id);
  }

  getSales() {
    return this.http.get<Sale[]>(this.baseUrl + 'admin/sales');
  }

  getSale(productId: number) {
    return this.http.get<Sale>(this.baseUrl + 'admin/sales/' + productId);
  }

  saveSale(productId: number, sale: SaleToSave) {
    return this.http.put<Sale>(this.baseUrl + 'admin/sales/' + productId, sale);
  }

  removeSale(productId: number) {
    return this.http.delete(this.baseUrl + 'admin/sales/' + productId);
  }

}
