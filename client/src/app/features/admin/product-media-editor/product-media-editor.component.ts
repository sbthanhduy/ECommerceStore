import { CdkDrag, CdkDragHandle, CdkDropList, moveItemInArray } from '@angular/cdk/drag-drop';
import { HttpEventType } from '@angular/common/http';
import { Component, ElementRef, WritableSignal, computed, inject, input, model, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { MatButton, MatIconButton } from '@angular/material/button';
import { MatFormField, MatLabel } from '@angular/material/form-field';
import { MatIcon } from '@angular/material/icon';
import { MatInput } from '@angular/material/input';
import { MatProgressBar } from '@angular/material/progress-bar';
import { MatOption, MatSelect } from '@angular/material/select';
import { EMPTY, Subject, catchError, concatMap, finalize, tap } from 'rxjs';
import { AdminService } from '../../../core/services/admin.service';
import { ProductMedia } from '../../../shared/models/product';
import { VideoLengthPipe } from '../../../shared/pipes/video-length.pipe';

type Upload = {
  file: File;
  percent: WritableSignal<number>;
}

// The server checks the same
const megabyte = 1024 * 1024;
const maxMegabytes: Record<string, number> = {
  'image/jpeg': 10, 'image/png': 10, 'image/webp': 10, 'video/mp4': 40, 'video/quicktime': 40
};

/** The pictures and videos of a product: add, sort, describe and remove them. */
@Component({
  selector: 'app-product-media-editor',
  imports: [
    CdkDrag,
    CdkDragHandle,
    CdkDropList,
    FormsModule,
    MatButton,
    MatIconButton,
    MatFormField,
    MatIcon,
    MatInput,
    MatLabel,
    MatOption,
    MatProgressBar,
    MatSelect,
    VideoLengthPipe
  ],
  templateUrl: './product-media-editor.component.html',
  host: {
    '(document:dragover)': 'onFileDrag($event)',
    '(document:drop)': 'onFileDrag($event)'
  }
})
export class ProductMediaEditorComponent {
  private adminService = inject(AdminService);
  private element = inject<ElementRef<HTMLElement>>(ElementRef);
  private queue = new Subject<Upload>();
  media = model.required<ProductMedia[]>();
  colours = input.required<string[]>();
  mainId = computed(() => this.media().find(x => x.kind === 'Picture')?.id);
  uploads = signal<Upload[]>([]);
  problems = signal<string[]>([]);
  accept = Object.keys(maxMegabytes).join(',');
  link = '';

  constructor() {
    // One after the other, so they keep the order in which they were chosen
    this.queue.pipe(concatMap(x => this.upload(x)), takeUntilDestroyed()).subscribe();
  }

  /** Files can be dropped anywhere. The browser would open them otherwise, and the whole form would be lost. */
  onFileDrag(event: DragEvent) {
    if (!event.dataTransfer?.types.includes('Files')) return;

    event.preventDefault();
    if (event.type === 'drop') this.addFiles(event.dataTransfer.files);
  }

  addFiles(files: FileList | null) {
    this.problems.set([]);

    for (const file of Array.from(files ?? [])) {
      const max = maxMegabytes[file.type];

      if (!max) {
        this.addProblem(`${file.name} is not a JPG, PNG or WebP picture, or an MP4 video`);
      } else if (file.size > max * megabyte) {
        this.addProblem(`${file.name} has ${Math.ceil(file.size / megabyte)} MB, and can have ${max} MB at most`);
      } else {
        const upload = { file, percent: signal(0) };
        this.uploads.update(list => [...list, upload]);
        this.queue.next(upload);
      }
    }

    // The progress and the problems are at the end of the list
    setTimeout(() => this.element.nativeElement.scrollIntoView({ block: 'end' }));
  }

  private upload(upload: Upload) {
    return this.adminService.uploadMedia(upload.file).pipe(
      tap(event => {
        if (event.type === HttpEventType.UploadProgress)
          upload.percent.set(100 * event.loaded / (event.total || event.loaded));
        if (event.type === HttpEventType.Response) this.media.update(list => [...list, event.body!]);
      }),
      catchError(() => {
        this.addProblem(`${upload.file.name} could not be uploaded`);
        return EMPTY;
      }),
      finalize(() => this.uploads.update(list => list.filter(x => x !== upload)))
    );
  }

  private addProblem(problem: string) {
    this.problems.update(list => [...list, problem]);
  }

  addLink() {
    if (!this.link.trim()) return;

    this.adminService.addYouTubeVideo(this.link).subscribe({
      next: video => {
        this.media.update(list => [...list, video]);
        this.link = '';
      },
      error: () => {} // the message is already on the screen
    });
  }

  move(from: number, to: number) {
    const list = [...this.media()];
    moveItemInArray(list, from, to);
    this.media.set(list);
  }

  moveWithKey(event: Event, from: number, by: number) {
    event.preventDefault();
    const handle = event.currentTarget as HTMLElement;
    this.move(from, from + by);
    // The row was taken out of the page for a moment, which loses the focus
    setTimeout(() => handle.focus());
  }

  remove(item: ProductMedia) {
    this.media.update(list => list.filter(x => x !== item));
  }
}
