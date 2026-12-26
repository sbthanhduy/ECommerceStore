import { Pipe, PipeTransform } from '@angular/core';

const labels: Record<string, string> = {
  Pending: 'Awaiting payment',
  PaymentReceived: 'Paid',
  PaymentFailed: 'Payment failed',
  PaymentMismatch: 'Payment under review'
};

@Pipe({
  name: 'orderStatus',
  standalone: true
})
export class OrderStatusPipe implements PipeTransform {
  transform(status: string) {
    return labels[status] ?? status;
  }
}
