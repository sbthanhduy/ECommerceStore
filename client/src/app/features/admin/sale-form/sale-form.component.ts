import { CurrencyPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, OnInit, inject } from '@angular/core';
import { FormArray, FormBuilder, FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButton } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatError, MatFormField, MatHint, MatLabel } from '@angular/material/form-field';
import { MatInput } from '@angular/material/input';
import { AdminService } from '../../../core/services/admin.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { Sale } from '../../../shared/models/sale';

/** Opened with the id of a product. Closes with true when the sale was saved. */
@Component({
  selector: 'app-sale-form',
  imports: [CurrencyPipe, ReactiveFormsModule, MatDialogModule, MatButton, MatError, MatFormField, MatHint, MatInput, MatLabel],
  templateUrl: './sale-form.component.html',
  changeDetection: ChangeDetectionStrategy.Eager
})
export class SaleFormComponent implements OnInit {
  private adminService = inject(AdminService);
  private snack = inject(SnackbarService);
  private dialogRef = inject(MatDialogRef<SaleFormComponent>);
  private productId = inject<number>(MAT_DIALOG_DATA);
  private fb = inject(FormBuilder);
  timeZone = Intl.DateTimeFormat().resolvedOptions().timeZone;
  sale?: Sale;
  /** One per variant, or a single one for a product without variants. */
  rows: {name: string, price: number}[] = [];
  prices = new FormArray<FormControl<number | null>>([]);
  saving = false;
  errors: string[] = [];

  form = this.fb.group({
    percent: [null as number | null, [Validators.min(1), Validators.max(99)]],
    startsAt: ['', Validators.required],
    endsAt: ['', Validators.required],
    limit: [null as number | null, [Validators.min(1), Validators.max(1000), Validators.pattern(/^\d+$/)]]
  });

  ngOnInit() {
    this.adminService.getSale(this.productId).subscribe({
      next: sale => {
        this.rows = sale.variants.length > 0 ? sale.variants : [{name: sale.productName, price: sale.price}];
        const salePrices = sale.variants.length > 0 ? sale.variants.map(x => x.salePrice) : [sale.salePrice];
        salePrices.forEach((salePrice, i) => this.prices.push(new FormControl(salePrice ?? null,
          [Validators.min(0.01), Validators.max(this.rows[i].price - 0.01)])));

        const nextWeek = new Date();
        nextWeek.setDate(nextWeek.getDate() + 7);
        // An ended sale is a good start for the next one, but not its dates
        const keepDates = sale.status === 'Scheduled' || sale.status === 'Running';
        this.form.patchValue({
          startsAt: this.toInput(keepDates ? new Date(sale.startsAt!) : new Date()),
          endsAt: this.toInput(keepDates ? new Date(sale.endsAt!) : nextWeek),
          limit: sale.limit ?? null
        });
        this.sale = sale;
      },
      error: () => this.dialogRef.close()
    });
  }

  get endsBeforeStart() {
    const {startsAt, endsAt} = this.form.value;
    return !!startsAt && !!endsAt && new Date(endsAt) <= new Date(startsAt);
  }

  get canSave() {
    return !this.saving && this.form.valid && this.prices.valid && !this.endsBeforeStart &&
      this.prices.value.some(x => x != null);
  }

  applyPercent() {
    const percent = this.form.value.percent ?? 0;
    this.prices.setValue(this.rows.map(x => Math.round(x.price * (100 - percent)) / 100));
    this.prices.markAllAsTouched();
  }

  save() {
    if (!this.sale || !this.canSave) return;
    const {startsAt, endsAt, limit} = this.form.getRawValue();
    const prices = this.prices.value;

    this.saving = true;
    this.adminService.saveSale(this.productId, {
      salePrice: this.sale.variants.length > 0 ? null : prices[0] ?? null,
      variants: this.sale.variants.map((x, i) => ({id: x.id, salePrice: prices[i] ?? null})),
      startsAt: new Date(startsAt!).toISOString(),
      endsAt: new Date(endsAt!).toISOString(),
      limit
    }).subscribe({
      next: () => {
        this.snack.success('Sale saved');
        this.dialogRef.close(true);
      },
      error: errors => {
        this.saving = false;
        this.errors = Array.isArray(errors) ? errors : [];
      }
    });
  }

  // The input wants local time without a time zone
  private toInput(date: Date) {
    return new Date(date.getTime() - date.getTimezoneOffset() * 60000).toISOString().slice(0, 16);
  }
}
