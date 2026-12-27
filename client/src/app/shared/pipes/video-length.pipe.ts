import { Pipe, PipeTransform } from '@angular/core';

/** 84 becomes 1:24 */
@Pipe({ name: 'videoLength' })
export class VideoLengthPipe implements PipeTransform {
  transform(seconds?: number | null) {
    return seconds ? `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, '0')}` : '';
  }
}
