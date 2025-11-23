/**
 * API Configuration for NSwag Generated Clients
 * 
 * This file provides the InjectionToken for the API base URL.
 * The token is used by all generated API client classes to construct HTTP requests.
 * 
 * Why InjectionToken?
 * - Type-safe dependency injection for non-class dependencies (like strings)
 * - Enables testing with different base URLs
 * - Follows Angular best practices for configuration values
 * 
 * Usage in app.config.ts:
 * ```typescript
 * import { API_BASE_URL } from './core/api/api-config';
 * 
 * providers: [
 *   { provide: API_BASE_URL, useValue: 'http://localhost:5122' }
 * ]
 * ```
 */
import { InjectionToken } from '@angular/core';

/**
 * Injection token for the API base URL
 * Used by NSwag generated clients to determine the backend endpoint
 */
export const API_BASE_URL = new InjectionToken<string>('API_BASE_URL');
