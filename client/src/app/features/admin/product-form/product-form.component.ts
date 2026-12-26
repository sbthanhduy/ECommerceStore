import { Component, inject } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButton } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormField, MatLabel } from '@angular/material/form-field';
import { MatInput } from '@angular/material/input';
import { AdminService } from '../../../core/services/admin.service';
import { Product } from '../../../shared/models/product';

@Component({
  selector: 'app-product-form',
  standalone: true,
  imports: [ReactiveFormsModule, MatDialogModule, MatButton, MatFormField, MatLabel, MatInput],
  templateUrl: './product-form.component.html'
})
export class ProductFormComponent {
  private adminService = inject(AdminService);
  private dialogRef = inject(MatDialogRef<ProductFormComponent>);
  product = inject<Product | undefined>(MAT_DIALOG_DATA);
  picture?: File;
  saving = false;
  errors: string[] = [];

  form = inject(FormBuilder).nonNullable.group({
    name: [this.product?.name ?? '', Validators.required],
    description: [this.product?.description ?? '', Validators.required],
    brand: [this.product?.brand ?? '', Validators.required],
    type: [this.product?.type ?? '', Validators.required],
    price: [this.product?.price ?? 0, [Validators.required, Validators.min(0.01)]],
    quantityInStock: [this.product?.quantityInStock ?? 0,
      [Validators.required, Validators.min(0), Validators.pattern(/^\d+$/)]]
  });

  onPictureSelected(event: Event) {
    this.picture = (event.target as HTMLInputElement).files?.[0];
  }

  save() {
    const data = new FormData();
    for (const [key, value] of Object.entries(this.form.getRawValue())) data.append(key, String(value));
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
