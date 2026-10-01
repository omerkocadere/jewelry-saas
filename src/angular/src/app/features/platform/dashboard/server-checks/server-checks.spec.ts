import { TestBed } from '@angular/core/testing';
import type { SystemHealthDto } from '@core/api/models';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { providePrimeNG } from 'primeng/config';
import { describe, expect, it } from 'vitest';
import { ServerChecks } from './server-checks';

const REPORT: SystemHealthDto = {
  status: 'Degraded',
  checkedAt: '2026-10-01T09:30:00Z',
  durationMs: 41.2,
  checks: [
    {
      name: 'database',
      status: 'Healthy',
      description: null,
      durationMs: 12.3,
      partOfReadyz: true,
    },
    {
      name: 'rate-feed',
      status: 'Degraded',
      description: 'Cannot read the rate table since 2026-10-01 02:31:35Z.',
      durationMs: 0.2,
      partOfReadyz: false,
    },
    {
      name: 'new-check',
      status: 'Healthy',
      description: 'All good.',
      durationMs: 1,
      partOfReadyz: false,
    },
  ],
};

async function render(): Promise<HTMLElement> {
  await TestBed.configureTestingModule({
    imports: [ServerChecks],
    providers: [providePrimeNG({}), provideTranslocoTesting()],
  }).compileComponents();

  const fixture = TestBed.createComponent(ServerChecks);
  fixture.componentRef.setInput('health', REPORT);
  await fixture.whenStable();

  return fixture.nativeElement as HTMLElement;
}

describe('ServerChecks', () => {
  it('names each check and says what it looks at, in the reader’s language', async () => {
    const text = (await render()).textContent ?? '';

    expect(text).toContain('dashboard.serverChecks.database.name');
    expect(text).toContain('dashboard.serverChecks.database.purpose');
    expect(text).toContain('dashboard.serverChecks.rateFeed.name');
    expect(text).toContain('dashboard.serverChecks.critical');
  });

  /** A working check's own words are noise; a failing one's are the reason. */
  it('shows a check’s own account only when something is wrong', async () => {
    const text = (await render()).textContent ?? '';

    expect(text).toContain('Cannot read the rate table since 2026-10-01 02:31:35Z.');
    expect(text).not.toContain('All good.');
  });

  it('still lists a check it does not know, under its registered name', async () => {
    expect((await render()).textContent).toContain('new-check');
  });
});
