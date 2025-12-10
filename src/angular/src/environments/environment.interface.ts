/**
 * Environment configuration interface
 * Defines the structure for both development and production environments
 */
export interface Environment {
  production: boolean;
  apiUrl: string;
  localUrl?: string; // Optional: Only used in development for localhost testing
}
