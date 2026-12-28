import { Component, inject, Signal } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogClose } from '@angular/material/dialog';
import { MatIcon } from '@angular/material/icon';
import { ShopFiltersComponent } from '../shop-filters/shop-filters.component';

@Component({
  selector: 'app-filters-dialog',
  imports: [MatButton, MatDialogClose, MatIcon, ShopFiltersComponent],
  templateUrl: './filters-dialog.component.html'
})
export class FiltersDialogComponent {
  /** How many products there are with the chosen filters. */
  count = inject<Signal<number>>(MAT_DIALOG_DATA);
}
