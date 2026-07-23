import { CanMatchFn } from '@angular/router';
import { environment } from '../../../environments/environment';

/**
 * canMatch guard — hides the register route while self-registration is closed
 * (sales-led onboarding). Mirrors the backend `Registration:Enabled` kill switch.
 * When false the route never matches (falls through to the wildcard) and the lazy
 * register bundle is never downloaded. Flip `environment.registrationEnabled`
 * together with the backend flag to reopen public sign-up.
 */
export const registrationEnabledGuard: CanMatchFn = () => environment.registrationEnabled;
