import { Pipe, type PipeTransform } from '@angular/core';
import { formatPhone } from './phone';

/** {@link formatPhone} as a template binding. */
@Pipe({ name: 'phone' })
export class PhonePipe implements PipeTransform {
  transform(value: string | null | undefined): string {
    return formatPhone(value);
  }
}
