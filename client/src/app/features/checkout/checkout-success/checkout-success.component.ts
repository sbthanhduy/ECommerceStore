import { ChangeDetectionStrategy, Component, OnDestroy, computed, inject } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { SignalrService } from '../../../core/services/signalr.service';
import { CurrencyPipe, DatePipe } from '@angular/common';
import { AddressPipe } from '../../../shared/pipes/address.pipe';
import { PaymentCardPipe } from '../../../shared/pipes/payment-card.pipe';
import { OrderService } from '../../../core/services/order.service';

@Component({
  selector: 'app-checkout-success',
  imports: [
    MatButton,
    RouterLink,
    DatePipe,
    AddressPipe,
    CurrencyPipe,
    PaymentCardPipe
  ],
  templateUrl: './checkout-success.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './checkout-success.component.scss'
})
export class CheckoutSuccessComponent implements OnDestroy {
  signalrService = inject(SignalrService);
  private orderService = inject(OrderService);
  // The notification carries the paid status, but the page doesn't depend on it arriving
  order = computed(() => {
    const completed = this.orderService.completedOrder();
    const notified = this.signalrService.orderSignal();
    return notified?.id === completed?.id ? notified : completed;
  });

  ngOnDestroy(): void {
    this.orderService.completedOrder.set(null);
    this.signalrService.orderSignal.set(null);
  }
}
