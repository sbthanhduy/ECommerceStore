import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { Router } from '@angular/router';
import { WishlistService } from '../../core/services/wishlist.service';
import { EmptyStateComponent } from '../../shared/components/empty-state/empty-state.component';
import { ProductItemComponent } from '../shop/product-item/product-item.component';

@Component({
  selector: 'app-wishlist',
  imports: [ProductItemComponent, EmptyStateComponent],
  templateUrl: './wishlist.component.html',
  changeDetection: ChangeDetectionStrategy.Eager
})
export class WishlistComponent {
  wishlistService = inject(WishlistService);
  router = inject(Router);
}
