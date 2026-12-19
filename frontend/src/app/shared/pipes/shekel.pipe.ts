import { Pipe, PipeTransform } from '@angular/core';

const NUMBER = new Intl.NumberFormat('he-IL', { maximumFractionDigits: 2 });

/** 11460 → "11,460 ₪". Prices come from the server; this only formats them. */
@Pipe({ name: 'shekel' })
export class ShekelPipe implements PipeTransform {
  /** מעצב מספר כמחיר בשקלים ("11,460 ₪"), ומחזיר מחרוזת ריקה כשאין ערך. */
  transform(value: number | null | undefined): string {
    return value === null || value === undefined ? '' : `${NUMBER.format(value)} ₪`;
  }
}
