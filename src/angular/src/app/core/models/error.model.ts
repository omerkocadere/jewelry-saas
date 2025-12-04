/** Custom validation error format: [{ code, description, type }] */
export interface ValidationError {
  code: string;
  description: string;
  type: string;
}

/** ASP.NET ModelState format: { "FieldName": ["Error 1", "Error 2"] } */
export type ModelStateErrors = Record<string, string[]>;

/** RFC 7807 Problem Details with flexible errors field */
export interface ProblemDetails {
  type?: string;
  title?: string;
  status?: number;
  detail?: string;
  instance?: string;
  traceId?: string;
  errors?: ValidationError[] | ModelStateErrors;
  [key: string]: unknown;
}
