import { ChangeDetectionStrategy, Component, OnInit, inject } from '@angular/core';
import { OrderService } from '../../../core/services/order.service';
import { ActivatedRoute, Router } from '@angular/router';
import { Order } from '../../../shared/models/order';
import { MatCardModule } from '@angular/material/card';
import { MatButton } from '@angular/material/button';
import { CurrencyPipe, DatePipe } from '@angular/common';
import { AddressPipe } from "../../../shared/pipes/address.pipe";
import { PaymentCardPipe } from "../../../shared/pipes/payment-card.pipe";
import { AccountService } from '../../../core/services/account.service';
import { AdminService } from '../../../core/services/admin.service';
import { DialogService } from '../../../core/services/dialog.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { OrderStatusPipe } from '../../../shared/pipes/order-status.pipe';
import { OrderAdminActionsComponent } from '../admin-actions/order-admin-actions.component';

@Component({
  selector: 'app-order-detailed',
  imports: [
    MatCardModule,
    MatButton,
    DatePipe,
    CurrencyPipe,
    AddressPipe,
    PaymentCardPipe,
    OrderStatusPipe,
    OrderAdminActionsComponent
],
  templateUrl: './order-detailed.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './order-detailed.component.scss'
})
export class OrderDetailedComponent implements OnInit {
  private orderService = inject(OrderService);
  private activatedRoute = inject(ActivatedRoute);
  private accountService = inject(AccountService);
  private adminService = inject(AdminService);
  private router = inject(Router);
  private dialogService = inject(DialogService);
  private snack = inject(SnackbarService);
  isAdmin = this.accountService.isAdmin;
  order?: Order;
  buttonText = this.accountService.isAdmin() ? 'Return to admin' : 'Return to orders'

  ngOnInit(): void {
    this.loadOrder();
  }

  get canCancel() {
    return ['Pending', 'PaymentFailed', 'PaymentReceived'].includes(this.order?.status ?? '');
  }

  async cancelOrder() {
    if (!this.order) return;
    const confirmed = await this.dialogService.confirm('Cancel order',
      'Are you sure? If you have already paid, you will get your money back');
    if (!confirmed) return;

    this.orderService.cancelOrder(this.order.id).subscribe({
      next: order => {
        this.order = order;
        this.snack.success('Your order has been cancelled');
      }
    });
  }

  onReturnClick() {
    this.accountService.isAdmin() 
      ? this.router.navigateByUrl('/admin')
      : this.router.navigateByUrl('/orders')
  }

  loadOrder() {
    const id = this.activatedRoute.snapshot.paramMap.get('id');
    if (!id) return;

    const loadOrderData = this.accountService.isAdmin()
      ? this.adminService.getOrder(+id)
      : this.orderService.getOrderDetailed(+id);

    loadOrderData.subscribe({
      next: order => this.order = order
    })
  }
}
