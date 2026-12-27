import { Component, ElementRef, afterRenderEffect, computed, inject, input, signal, untracked, viewChild } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { MatIcon } from '@angular/material/icon';
import { DomSanitizer } from '@angular/platform-browser';
import { ProductMedia } from '../../../shared/models/product';
import { VideoLengthPipe } from '../../../shared/pipes/video-length.pipe';
import { PictureDialogComponent } from '../picture-dialog/picture-dialog.component';

/** The pictures and videos of a product, next to each other in a strip that can be swiped. */
@Component({
  selector: 'app-product-gallery',
  imports: [MatIcon, VideoLengthPipe],
  templateUrl: './product-gallery.component.html',
  styleUrl: './product-gallery.component.scss'
})
export class ProductGalleryComponent {
  private dialog = inject(MatDialog);
  private sanitizer = inject(DomSanitizer);
  private strip = viewChild.required<ElementRef<HTMLElement>>('strip');
  private settled?: ReturnType<typeof setTimeout>;

  media = input.required<ProductMedia[]>();
  productName = input.required<string>();
  /** The colour the customer chose. Pictures of other colours are left out. */
  colour = input('');

  shown = computed(() => {
    const colour = this.colour();
    const matching = this.media().filter(x => !colour || !x.colour || x.colour === colour);
    return matching.length > 0 ? matching : this.media();
  });
  index = signal(0);
  current = computed<ProductMedia | undefined>(() => this.shown()[this.index()]);
  /** Id of the video that was started */
  playing = signal<number | undefined>(undefined);
  failed = signal(false);

  constructor() {
    // A chosen colour starts with its own first picture
    afterRenderEffect(() => {
      const colour = this.colour();
      const first = this.shown().findIndex(x => colour && x.colour === colour);
      untracked(() => this.show(Math.max(first, 0), 'instant'));
    });
  }

  show(index: number, behavior: ScrollBehavior = 'auto') {
    const strip = this.strip().nativeElement;
    const count = this.shown().length;
    strip.scrollTo({ left: (index + count) % count * strip.clientWidth, behavior });
  }

  onScroll() {
    const { scrollLeft, clientWidth } = this.strip().nativeElement;
    this.index.set(Math.round(scrollLeft / clientWidth));

    // Turning a phone also scrolls for a moment, and must not stop the video
    clearTimeout(this.settled);
    this.settled = setTimeout(() => {
      if (this.playing() !== this.current()?.id) this.playing.set(undefined);
    }, 300);
  }

  play(item: ProductMedia) {
    this.failed.set(false);
    this.playing.set(item.id);
  }

  /** Only loaded after pressing play. Until then, a still picture is all that comes from YouTube. */
  player(item: ProductMedia) {
    return this.sanitizer.bypassSecurityTrustResourceUrl(
      `https://www.youtube-nocookie.com/embed/${item.videoUrl!.split('/').pop()}?autoplay=1&playsinline=1&rel=0`);
  }

  enlarge() {
    const pictures = this.shown().filter(x => x.kind === 'Picture');
    const dialog = this.dialog.open(PictureDialogComponent, {
      data: { pictures, index: pictures.indexOf(this.current()!), productName: this.productName() },
      width: '100vw',
      height: '100dvh',
      maxWidth: '100vw',
      panelClass: 'picture-dialog'
    });

    dialog.beforeClosed().subscribe(() =>
      this.show(this.shown().indexOf(dialog.componentInstance.current()), 'instant'));
  }
}
