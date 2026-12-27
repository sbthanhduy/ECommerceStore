import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, OnInit, inject, input } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButton, MatIconButton } from '@angular/material/button';
import { MatFormField, MatLabel } from '@angular/material/form-field';
import { MatIcon } from '@angular/material/icon';
import { MatInput } from '@angular/material/input';
import { AccountService } from '../../../core/services/account.service';
import { ShopService } from '../../../core/services/shop.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { ProductReviews, Review } from '../../../shared/models/review';

@Component({
  selector: 'app-product-reviews',
  imports: [DatePipe, FormsModule, MatButton, MatIconButton, MatFormField, MatLabel, MatIcon, MatInput],
  templateUrl: './product-reviews.component.html',
  changeDetection: ChangeDetectionStrategy.Eager
})
export class ProductReviewsComponent implements OnInit {
  private shopService = inject(ShopService);
  private snack = inject(SnackbarService);
  accountService = inject(AccountService);
  productId = input.required<number>();
  data?: ProductReviews;
  stars = [1, 2, 3, 4, 5];
  rating = 0;
  comment = '';
  private pageIndex = 1;

  ngOnInit() {
    this.load();
  }

  load() {
    this.pageIndex = 1;
    this.shopService.getReviews(this.productId(), 1).subscribe({
      next: data => {
        this.data = data;
        const mine = data.reviews.find(x => x.isMine);
        this.rating = mine?.rating ?? 0;
        this.comment = mine?.comment ?? '';
      }
    });
  }

  loadMore() {
    this.pageIndex++;
    this.shopService.getReviews(this.productId(), this.pageIndex).subscribe({
      next: data => this.data = { ...data, reviews: [...this.data!.reviews, ...data.reviews] }
    });
  }

  save() {
    this.shopService.saveReview(this.productId(), this.rating, this.comment).subscribe({
      next: () => {
        this.snack.success('Thank you for your review');
        this.load();
      }
    });
  }

  delete(review: Review) {
    this.shopService.deleteReview(this.productId(), review.id).subscribe({
      next: () => this.load()
    });
  }
}
