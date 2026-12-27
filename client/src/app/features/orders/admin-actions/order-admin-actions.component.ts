import { ChangeDetectionStrategy, Component, inject, input, output } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButton } from '@angular/material/button';
import { MatCheckbox } from '@angular/material/checkbox';
import { MatFormField, MatLabel } from '@angular/material/form-field';
import { MatInput } from '@angular/material/input';
import { CurrencyPipe } from '@angular/common';
import { Observable } from 'rxjs';
import { AdminService } from '../../../core/services/admin.service';
import { DialogService } from '../../../core/services/dialog.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { Order } from '../../../shared/models/order';

@Component({
  selector: 'app-order-admin-actions',
  imports: [FormsModule, MatButton, MatCheckbox, MatFormField, MatLabel, MatInput, CurrencyPipe],
  templateUrl: './order-admin-actions.component.html',
  changeDetection: ChangeDetectionStrategy.Eager
})
export class OrderAdminActionsComponent {
  private adminService = inject(AdminService);
  private dialogService = inject(DialogService);
  private snack = inject(SnackbarService);
  order = input.required<Order>();
  orderChange = output<Order>();
  carrier = '';
  trackingNumber = '';
  refundAmount: number | null = null;
  restock = false;

  get remaining() {
    return Math.round((this.order().total - this.order().refundedAmount) * 100) / 100;
  }

  get canRefund() {
    return ['PaymentReceived', 'PaymentMismatch', 'Shipped', 'Delivered'].includes(this.order().status);
  }

  ship() {
    this.run(this.adminService.shipOrder(this.order().id, this.carrier, this.trackingNumber), 'Order shipped');
  }

  deliver() {
    this.run(this.adminService.markDelivered(this.order().id), 'Order delivered');
  }

  async refund() {
    const amount = this.refundAmount;
    const confirmed = await this.dialogService.confirm('Confirm refund',
      `Refund $${(amount ?? this.remaining).toFixed(2)} to the customer? This cannot be undone`);

    if (confirmed) this.run(this.adminService.refundOrder(this.order().id, amount, this.restock), 'Refund sent');
  }

  private run(action: Observable<Order>, message: string) {
    action.subscribe({
      next: order => {
        this.refundAmount = null;
        this.orderChange.emit(order);
        this.snack.success(message);
      }
    });
  }
}
