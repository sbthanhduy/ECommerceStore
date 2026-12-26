import { Component, inject, OnInit } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { MatCard } from '@angular/material/card';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { AccountService } from '../../../core/services/account.service';

@Component({
  selector: 'app-confirm-email',
  standalone: true,
  imports: [MatCard, MatButton, RouterLink],
  templateUrl: './confirm-email.component.html'
})
export class ConfirmEmailComponent implements OnInit {
  private accountService = inject(AccountService);
  private params = inject(ActivatedRoute).snapshot.queryParamMap;
  status: 'busy' | 'confirmed' | 'failed' = 'busy';

  ngOnInit() {
    this.accountService.confirmEmail(this.params.get('userId') ?? '', this.params.get('code') ?? '').subscribe({
      next: () => {
        this.status = 'confirmed';
        if (this.accountService.currentUser()) this.accountService.getUserInfo().subscribe();
      },
      error: () => this.status = 'failed'
    });
  }
}
