import { Component } from '@angular/core';
import { RouterLink } from '@angular/router';
import { shopName } from '../../shared/shop-name';

@Component({
  selector: 'app-footer',
  imports: [RouterLink],
  templateUrl: './footer.component.html'
})
export class FooterComponent {
  shopName = shopName;
}
