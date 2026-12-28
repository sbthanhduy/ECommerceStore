import { NgTemplateOutlet } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import {MatIcon} from '@angular/material/icon';
import { NavigationEnd, Router, RouterLink, RouterLinkActive } from '@angular/router';
import { filter, map } from 'rxjs';
import { BusyService } from '../../core/services/busy.service';
import { MatProgressBar } from '@angular/material/progress-bar';
import { CartService } from '../../core/services/cart.service';
import { AccountService } from '../../core/services/account.service';
import { MatMenu, MatMenuItem, MatMenuTrigger } from '@angular/material/menu';
import { MatDivider } from '@angular/material/divider';
import { environment } from '../../../environments/environment';
import { IsAdminDirective } from '../../shared/directives/is-admin.directive';
import { shopName } from '../../shared/shop-name';
import { SearchBoxComponent } from '../search-box/search-box.component';

@Component({
  selector: 'app-header',
  imports: [
    MatIcon,
    NgTemplateOutlet,
    RouterLink,
    RouterLinkActive,
    MatProgressBar,
    MatMenuTrigger,
    MatMenu,
    MatDivider,
    MatMenuItem,
    IsAdminDirective,
    SearchBoxComponent
  ],
  templateUrl: './header.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './header.component.scss'
})
export class HeaderComponent {
  shopName = shopName;
  production = environment.production;
  busyService = inject(BusyService);
  cartService = inject(CartService);
  accountService = inject(AccountService);
  private router = inject(Router);

  // Both are the shop page, only the address says which one it is
  page = toSignal(this.router.events.pipe(
    filter(event => event instanceof NavigationEnd),
    map(event => {
      const url = this.router.parseUrl(event.urlAfterRedirects);
      if (url.root.children['primary']?.segments[0]?.path !== 'shop') return '';
      return url.queryParamMap.get('onSale') === 'true' ? 'sale' : 'shop';
    })
  ));

  logout() {
    this.accountService.logout().subscribe({
      next: () => {
        this.accountService.currentUser.set(null);
        this.router.navigateByUrl('/');
      }
    })
  }
}
