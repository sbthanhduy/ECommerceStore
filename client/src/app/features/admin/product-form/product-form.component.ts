import { ChangeDetectionStrategy, Component, OnInit, inject } from '@angular/core';
import { FormArray, FormBuilder, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButton, MatIconButton } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormField, MatLabel } from '@angular/material/form-field';
import { MatIcon } from '@angular/material/icon';
import { MatInput } from '@angular/material/input';
import { AdminService } from '../../../core/services/admin.service';
import { Product, ProductVariant } from '../../../shared/models/product';

@Component({
  selector: 'app-product-form',
  imports: [ReactiveFormsModule, MatDialogModule, MatButton, MatIconButton, MatIcon, MatFormField, MatLabel, MatInput],
  templateUrl: './product-form.component.html',
  changeDetection: ChangeDetectionStrategy.Eager
})
export class ProductFormComponent implements OnInit {
  private adminService = inject(AdminService);
  private dialogRef = inject(MatDialogRef<ProductFormComponent>);
  product = inject<Product | undefined>(MAT_DIALOG_DATA);
  picture?: File;
  saving = false;
  errors: string[] = [];

  private fb = inject(FormBuilder).nonNullable;
  variants: FormArray<FormGroup> = this.fb.array(
    (this.product?.variants ?? []).map(x => this.createVariant(x)));

  form = this.fb.group({
    name: [this.product?.name ?? '', Validators.required],
    description: [this.product?.description ?? '', Validators.required],
    brand: [this.product?.brand ?? '', Validators.required],
    type: [this.product?.type ?? '', Validators.required],
    price: [this.product?.price ?? 0, [Validators.required, Validators.min(0.01)]],
    quantityInStock: [this.product?.quantityInStock ?? 0,
      [Validators.required, Validators.min(0), Validators.pattern(/^\d+$/)]]
  });

  private createVariant(variant?: ProductVariant): FormGroup {
    return this.fb.group({
      id: [variant?.id],
      size: [variant?.size ?? ''],
      colour: [variant?.colour ?? ''],
      price: [variant?.price ?? this.product?.price ?? 0, [Validators.required, Validators.min(0.01)]],
      quantityInStock: [variant?.quantityInStock ?? 0,
        [Validators.required, Validators.min(0), Validators.pattern(/^\d+$/)]],
      originalQuantityInStock: [variant?.quantityInStock]
    }, { validators: group => group.value.size.trim() || group.value.colour.trim() ? null : { nameless: true } });
  }

  addVariant() {
    this.variants.push(this.createVariant());
    this.onVariantCountChange();
  }

  removeVariant(index: number) {
    this.variants.removeAt(index);
    this.onVariantCountChange();
  }

  // With variants, the server calculates the product's own price and stock
  private onVariantCountChange() {
    for (const control of [this.form.controls.price, this.form.controls.quantityInStock]) {
      if (this.variants.length > 0) control.disable();
      else control.enable();
    }
  }

  ngOnInit() {
    this.onVariantCountChange();
  }

  onPictureSelected(event: Event) {
    this.picture = (event.target as HTMLInputElement).files?.[0];
  }

  save() {
    const data = new FormData();
    for (const [key, value] of Object.entries(this.form.getRawValue())) data.append(key, String(value));
    if (this.variants.length > 0) data.set('price', String(this.variants.value[0].price));
    this.variants.value.forEach((variant, index) => {
      for (const [key, value] of Object.entries(variant)) {
        if (value != null) data.append(`variants[${index}].${key}`, String(value));
      }
    });
    if (this.picture) data.append('picture', this.picture);
    if (this.product) data.append('originalQuantityInStock', String(this.product.quantityInStock));

    this.saving = true;
    this.adminService.saveProduct(data, this.product?.id).subscribe({
      next: () => this.dialogRef.close(true),
      error: errors => {
        this.saving = false;
        this.errors = Array.isArray(errors) ? errors : [];
      }
    });
  }
}
