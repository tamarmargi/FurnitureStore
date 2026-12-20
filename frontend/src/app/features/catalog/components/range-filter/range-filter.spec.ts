import { ComponentFixture, TestBed } from '@angular/core/testing';
import { RangeFilter, RangeValue } from './range-filter';

describe('RangeFilter', () => {
  let fixture: ComponentFixture<RangeFilter>;
  let emitted: RangeValue[];
  const fields = () =>
    (fixture.nativeElement as HTMLElement).querySelectorAll<HTMLInputElement>('input[type=number]');

  beforeEach(async () => {
    TestBed.configureTestingModule({ imports: [RangeFilter] });
    fixture = TestBed.createComponent(RangeFilter);
    fixture.componentRef.setInput('label', 'מחיר');
    fixture.componentRef.setInput('boundMin', 1000);
    fixture.componentRef.setInput('boundMax', 8000);
    emitted = [];
    fixture.componentInstance.changed.subscribe((v) => emitted.push(v));
    await fixture.whenStable();
  });

  /** מקליד ערך בשדה ושולח change, כמו שהדפדפן עושה ביציאה מהשדה. */
  function type(input: HTMLInputElement, value: string) {
    input.value = value;
    input.dispatchEvent(new Event('change'));
  }

  it('sends the typed range, and an end left at its bound as no limit', () => {
    type(fields()[0], '2500');

    expect(emitted.at(-1)).toEqual({ min: 2500, max: null });
  });

  it('corrects a value beyond the bounds, also inside the field', () => {
    type(fields()[1], '99999');

    expect(fields()[1].value).toBe('8000');
    expect(emitted.at(-1)).toEqual({ min: null, max: null });
  });

  it('does not let the low end pass the high end', () => {
    type(fields()[1], '3000');
    type(fields()[0], '5000');

    expect(fields()[0].value).toBe('3000');
    expect(emitted.at(-1)).toEqual({ min: 3000, max: 3000 });
  });

  it('removes a limit when its field is emptied', () => {
    type(fields()[0], '2500');
    type(fields()[0], '');

    expect(fields()[0].value).toBe('1000');
    expect(emitted.at(-1)).toEqual({ min: null, max: null });
  });
});
