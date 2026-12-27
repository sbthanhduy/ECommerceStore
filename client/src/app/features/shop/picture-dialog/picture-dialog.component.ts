import { Component, ElementRef, Injector, afterNextRender, computed, inject, signal, viewChild } from '@angular/core';
import { MAT_DIALOG_DATA, MatDialogClose } from '@angular/material/dialog';
import { MatIcon } from '@angular/material/icon';
import { ProductMedia } from '../../../shared/models/product';

type PictureDialogData = {
  pictures: ProductMedia[];
  index: number;
  productName: string;
}

/** The pictures of a product as large as the screen, and twice that size after a click. */
@Component({
  selector: 'app-picture-dialog',
  imports: [MatDialogClose, MatIcon],
  templateUrl: './picture-dialog.component.html',
  styleUrl: './picture-dialog.component.scss',
  host: {
    '(keydown.arrowLeft)': 'step(-1)',
    '(keydown.arrowRight)': 'step(1)'
  }
})
export class PictureDialogComponent {
  private injector = inject(Injector);
  private area = viewChild.required<ElementRef<HTMLElement>>('area');
  data = inject<PictureDialogData>(MAT_DIALOG_DATA);
  index = signal(this.data.index);
  current = computed(() => this.data.pictures[this.index()]);
  zoomed = signal(false);

  step(by: number) {
    const count = this.data.pictures.length;
    this.zoomed.set(false);
    this.index.update(x => (x + by + count) % count);
  }

  /** Zooms in on the place that was clicked */
  toggleZoom(event?: MouseEvent) {
    this.zoomed.update(x => !x);
    if (event) afterNextRender(() => this.pan(event), { injector: this.injector });
  }

  /** The enlarged picture follows the mouse. On a phone it can be moved with a finger. */
  pan(event: MouseEvent) {
    const area = this.area().nativeElement;
    area.scrollTo(
      (area.scrollWidth - area.clientWidth) * event.clientX / area.clientWidth,
      (area.scrollHeight - area.clientHeight) * event.clientY / area.clientHeight);
  }
}
