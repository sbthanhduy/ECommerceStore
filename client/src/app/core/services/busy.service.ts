import { computed, Injectable, signal } from '@angular/core';

@Injectable({
  providedIn: 'root'
})
export class BusyService {
  private requests = signal(0);
  loading = computed(() => this.requests() > 0);

  busy() {
    this.requests.update(x => x + 1);
  }

  idle() {
    this.requests.update(x => Math.max(0, x - 1));
  }
}
