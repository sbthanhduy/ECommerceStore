import { Component, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute } from '@angular/router';
import { map } from 'rxjs';
import { ShopService } from '../../../core/services/shop.service';
import { ShopParams } from '../../../shared/models/shopParams';

/** Next to the products on a computer, and in a dialog on smaller screens. */
@Component({
  selector: 'app-shop-filters',
  templateUrl: './shop-filters.component.html',
  styleUrl: './shop-filters.component.scss'
})
export class ShopFiltersComponent {
  shopService = inject(ShopService);
  params = toSignal(inject(ActivatedRoute).queryParamMap.pipe(map(ShopParams.fromUrl)), { requireSync: true });
  showAll = signal(false);

  groups = computed(() => [
    { name: 'types' as const, title: 'Category', all: this.shopService.types() },
    { name: 'brands' as const, title: 'Brand', all: this.shopService.brands() }
  ].filter(group => group.all.length > 0).map(group => {
    const chosen = this.params()[group.name];
    const options = this.showAll() || group.all.length <= 10
      ? group.all : group.all.filter((x, i) => i < 8 || chosen.includes(x));

    return { ...group, chosen, options, hidden: group.all.length - options.length };
  }));

  toggle(name: 'types' | 'brands', option: string) {
    const chosen = this.params()[name];
    this.shopService.filter({
      [name]: chosen.includes(option) ? chosen.filter(x => x !== option) : [...chosen, option]
    });
  }

  clear() {
    this.shopService.filter({ onSale: null, types: null, brands: null });
  }
}
