import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { HeaderComponent } from "./layout/header/header.component";
import { AccountService } from './core/services/account.service';
import { SnackbarService } from './core/services/snackbar.service';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, HeaderComponent],
  templateUrl: './app.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './app.component.scss'
})
export class AppComponent {
  title = 'Skinet';
  accountService = inject(AccountService);
  private snack = inject(SnackbarService);

  resendConfirmation() {
    this.accountService.resendConfirmation().subscribe({
      next: () => this.snack.success('We have sent you a new link')
    });
  }
}
