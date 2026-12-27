import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButton } from '@angular/material/button';
import { MatCard } from '@angular/material/card';
import { ActivatedRoute, Router } from '@angular/router';
import { AccountService } from '../../../core/services/account.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { TextInputComponent } from '../../../shared/components/text-input/text-input.component';

@Component({
  selector: 'app-reset-password',
  imports: [ReactiveFormsModule, MatCard, MatButton, TextInputComponent],
  templateUrl: './reset-password.component.html',
  changeDetection: ChangeDetectionStrategy.Eager
})
export class ResetPasswordComponent {
  private accountService = inject(AccountService);
  private router = inject(Router);
  private snack = inject(SnackbarService);
  private params = inject(ActivatedRoute).snapshot.queryParamMap;
  validationErrors: string[] = [];

  form = inject(FormBuilder).nonNullable.group({
    newPassword: ['', Validators.required]
  });

  onSubmit() {
    this.accountService.resetPassword({
      email: this.params.get('email') ?? '',
      code: this.params.get('code') ?? '',
      newPassword: this.form.getRawValue().newPassword
    }).subscribe({
      next: () => {
        this.snack.success('Your password has been changed - you can now login');
        this.router.navigateByUrl('/account/login');
      },
      // The error interceptor turns validation problems into a list and shows everything else
      error: errors => this.validationErrors = Array.isArray(errors) ? errors : []
    });
  }
}
