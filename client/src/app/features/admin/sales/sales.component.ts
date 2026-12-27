import { CurrencyPipe, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, OnInit, inject } from '@angular/core';
import { MatIconButton } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatIcon } from '@angular/material/icon';
import { MatTableModule } from '@angular/material/table';
import { RouterLink } from '@angular/router';
import { AdminService } from '../../../core/services/admin.service';
import { DialogService } from '../../../core/services/dialog.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { Sale } from '../../../shared/models/sale';
import { SaleFormComponent } from '../sale-form/sale-form.component';

@Component({
  selector: 'app-admin-sales',
  imports: [CurrencyPipe, DatePipe, MatIconButton, MatIcon, MatTableModule, RouterLink],
  templateUrl: './sales.component.html',
  changeDetection: ChangeDetectionStrategy.Eager
})
export class SalesComponent implements OnInit {
  private adminService = inject(AdminService);
  private dialog = inject(MatDialog);
  private dialogService = inject(DialogService);
  private snack = inject(SnackbarService);
  displayedColumns = ['product', 'price', 'starts', 'ends', 'limit', 'status', 'action'];
  sales: Sale[] = [];
  loaded = false;

  ngOnInit() {
    this.load();
  }

  load() {
    this.adminService.getSales().subscribe({
      next: sales => {
        this.sales = sales;
        this.loaded = true;
      }
    });
  }

  edit(sale: Sale) {
    this.dialog.open(SaleFormComponent, { width: '700px', data: sale.productId }).afterClosed().subscribe({
      next: saved => {
        if (saved) this.load();
      }
    });
  }

  async remove(sale: Sale) {
    const confirmed = await this.dialogService.confirm('Remove sale', sale.status === 'Running'
      ? `End the sale of ${sale.productName} now? Customers pay the regular price again`
      : `Remove the sale of ${sale.productName}?`);
    if (!confirmed) return;

    this.adminService.removeSale(sale.productId).subscribe({
      next: () => {
        this.snack.success('Sale removed');
        this.load();
      }
    });
  }
}
