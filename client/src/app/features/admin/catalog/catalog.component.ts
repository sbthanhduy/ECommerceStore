import { ChangeDetectionStrategy, Component, OnInit, inject } from '@angular/core';
import { CurrencyPipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { MatButton, MatIconButton } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatFormField, MatLabel } from '@angular/material/form-field';
import { MatIcon } from '@angular/material/icon';
import { MatInput } from '@angular/material/input';
import { MatPaginator, PageEvent } from '@angular/material/paginator';
import { MatTableModule } from '@angular/material/table';
import { MatTooltip } from '@angular/material/tooltip';
import { AdminService } from '../../../core/services/admin.service';
import { DialogService } from '../../../core/services/dialog.service';
import { ShopService } from '../../../core/services/shop.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { Product, ProductDetails } from '../../../shared/models/product';
import { ShopParams } from '../../../shared/models/shopParams';
import { ProductFormComponent } from '../product-form/product-form.component';
import { SaleFormComponent } from '../sale-form/sale-form.component';

@Component({
  selector: 'app-admin-catalog',
  imports: [
    CurrencyPipe,
    FormsModule,
    MatButton,
    MatIconButton,
    MatFormField,
    MatLabel,
    MatIcon,
    MatInput,
    MatPaginator,
    MatTableModule,
    MatTooltip
  ],
  templateUrl: './catalog.component.html',
  changeDetection: ChangeDetectionStrategy.Eager
})
export class CatalogComponent implements OnInit {
  private shopService = inject(ShopService);
  private adminService = inject(AdminService);
  private dialog = inject(MatDialog);
  private dialogService = inject(DialogService);
  private snack = inject(SnackbarService);
  displayedColumns = ['picture', 'name', 'brand', 'type', 'price', 'stock', 'action'];
  products: Product[] = [];
  total = 0;
  params = new ShopParams();

  ngOnInit() {
    this.load();
  }

  load() {
    this.shopService.getProducts(this.params).subscribe({
      next: page => {
        this.products = page.data;
        this.total = page.count;
      }
    });
  }

  search() {
    this.params.pageNumber = 1;
    this.load();
  }

  onPageChange(event: PageEvent) {
    this.params.pageNumber = event.pageIndex + 1;
    this.params.pageSize = event.pageSize;
    this.load();
  }

  edit(product: Product) {
    // The list only has the first picture of every product
    this.shopService.getProduct(product.id).subscribe(details => this.openForm(details));
  }

  openForm(product?: ProductDetails) {
    this.dialog.open(ProductFormComponent, {
      width: '800px',
      maxWidth: '95vw',
      data: product,
      // A click next to the form must not throw away what was typed
      disableClose: true
    }).afterClosed().subscribe({
      next: saved => {
        if (saved) this.onChanged('Product saved');
      }
    });
  }

  openSale(product: Product) {
    this.dialog.open(SaleFormComponent, { width: '700px', data: product.id }).afterClosed().subscribe({
      next: saved => {
        if (saved) this.load();
      }
    });
  }

  async delete(product: Product) {
    const confirmed = await this.dialogService.confirm('Delete product',
      `Delete ${product.name}, including its reviews? This cannot be undone`);
    if (!confirmed) return;

    this.adminService.deleteProduct(product.id).subscribe({
      next: () => {
        if (this.products.length === 1 && this.params.pageNumber > 1) this.params.pageNumber--;
        this.onChanged('Product deleted');
      }
    });
  }

  private onChanged(message: string) {
    this.snack.success(message);
    this.shopService.resetFilters();
    this.load();
  }
}
