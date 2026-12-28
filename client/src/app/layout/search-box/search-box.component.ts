import { Component, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router } from '@angular/router';
import { map } from 'rxjs';

@Component({
  selector: 'app-search-box',
  templateUrl: './search-box.component.html'
})
export class SearchBoxComponent {
  private router = inject(Router);

  // From the address, so it is also right after a reload or going back
  text = toSignal(inject(ActivatedRoute).queryParamMap.pipe(map(params => params.get('search') ?? '')));

  search(event: Event, text: string) {
    event.preventDefault();
    this.router.navigate(['/shop'], { queryParams: { search: text.trim() || null } });
  }
}
