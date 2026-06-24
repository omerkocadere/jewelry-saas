import { Environment } from './environment.interface';

export const environment: Environment = {
  production: true,
  apiUrl: '',
  // Image CDN origin — must match AWS:CloudFront:DomainName in backend config. Used for preconnect.
  // ⚠ Verify this matches the live distribution domain before deploy.
  cdnUrl: 'https://d3imt6smofqsnj.cloudfront.net',
};
