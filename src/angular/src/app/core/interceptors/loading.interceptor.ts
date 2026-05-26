import { HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { BusyStore } from '@core/state';
import { finalize } from 'rxjs/operators';

export const loadingInterceptor: HttpInterceptorFn = (req, next) => {
  const busyStore = inject(BusyStore);

  // Increment the counter
  busyStore.show();

  return next(req).pipe(
    // When the request is completed, whether successful or failed
    finalize(() => {
      // Decrement the counter
      busyStore.hide();
    }),
  );
};
