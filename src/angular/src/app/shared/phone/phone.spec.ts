import { Component, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { form } from '@angular/forms/signals';
import { SIGNAL_FORM } from '@shared/forms';
import { providePrimeNG } from 'primeng/config';
import { InputMaskDirective } from 'primeng/inputmask';
import { InputText } from 'primeng/inputtext';
import { beforeEach, describe, expect, it } from 'vitest';
import { isWholePhone, phoneDigits } from './phone';

/**
 * The integration test is the one that matters: `pInputMask` rewrites the input's value itself, so
 * the bound field only learns about a paste if the directive dispatches a native `input` event
 * afterwards. PrimeNG 22.1.0-rc.1 did not — a pasted phone showed on screen and reached the server
 * as `null` from all three forms that use this mask (user, tenant, profile). rc.2 fixed it and
 * 22.1.0 shipped the fix, but the test stays: the failure is silent, so a regression would reach
 * production unnoticed — nothing errors, the number just vanishes on save.
 */
@Component({
  imports: [InputText, InputMaskDirective, SIGNAL_FORM],
  template: `<input
    pInputText
    pInputMask="(999) 999-9999"
    [formField]="contactForm.phoneNumber"
  />`,
})
class HostComponent {
  private readonly contact = signal({ phoneNumber: '' });
  readonly contactForm = form(this.contact);
}

describe('phoneDigits', () => {
  it('strips the mask down to the digits the API stores', () => {
    expect(phoneDigits('(555) 123-4567')).toBe('5551234567');
  });

  it('reports an unset phone as null rather than an empty string', () => {
    expect(phoneDigits('')).toBeNull();
    expect(phoneDigits('(___) ___-____')).toBeNull();
    expect(phoneDigits(null)).toBeNull();
    expect(phoneDigits(undefined)).toBeNull();
  });
});

describe('isWholePhone', () => {
  it('takes a Turkish number once its ten digits are typed', () => {
    expect(isWholePhone('0532 111 22')).toBe(false);
    expect(isWholePhone('532 111 22 33')).toBe(true);
  });

  it('takes a foreign number written with its country code from eight digits', () => {
    expect(isWholePhone('+356 2123 456')).toBe(true);
    expect(isWholePhone('00356 2123 456')).toBe(true);
    expect(isWholePhone('+356 212')).toBe(false);
  });
});

describe('masked phone field', () => {
  let fixture: ComponentFixture<HostComponent>;
  let host: HostComponent;
  let input: HTMLInputElement;

  const settle = async (): Promise<void> => {
    // The directive reformats inside a `setTimeout(0)`, so yielding the macrotask queue first.
    await new Promise((resolve) => setTimeout(resolve, 0));
    fixture.detectChanges();
    await fixture.whenStable();
  };

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [HostComponent],
      providers: [providePrimeNG({})],
    }).compileComponents();

    fixture = TestBed.createComponent(HostComponent);
    host = fixture.componentInstance;
    fixture.detectChanges();
    await fixture.whenStable();

    input = fixture.nativeElement.querySelector('input');
  });

  it('feeds a pasted number to the bound field, masked', async () => {
    // What a real paste leaves behind before the directive's `paste` handler runs.
    input.value = '5551234567';
    input.dispatchEvent(new Event('paste', { bubbles: true }));
    await settle();

    expect(input.value).toBe('(555) 123-4567');
    expect(phoneDigits(host.contactForm.phoneNumber().value())).toBe('5551234567');
  });
});
