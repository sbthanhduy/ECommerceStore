import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButton } from '@angular/material/button';
import { MatCard } from '@angular/material/card';
import { RouterLink } from '@angular/router';
import { AccountService } from '../../../core/services/account.service';
import { TextInputComponent } from '../../../shared/components/text-input/text-input.component';

@Component({
  selector: 'app-forgot-password',
  imports: [ReactiveFormsModule, MatCard, MatButton, RouterLink, TextInputComponent],
  templateUrl: './forgot-password.component.html',
  changeDetection: ChangeDetectionStrategy.Eager
})
export class ForgotPasswordComponent {
  private accountService = inject(AccountService);
  sent = false;

  form = inject(FormBuilder).nonNullable.group({
    email: ['', [Validators.required, Validators.email]]
  });

  onSubmit() {
    this.accountService.forgotPassword(this.form.getRawValue().email).subscribe({
      next: () => this.sent = true
    });
  }
}
