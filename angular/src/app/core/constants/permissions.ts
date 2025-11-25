//Application permission constants. These represent the core permissions available in the system

export const PERMISSIONS = {} as const;

export type PermissionValue = (typeof PERMISSIONS)[keyof typeof PERMISSIONS];

// Application role constants
export const ROLES = {} as const;

export type RoleValue = (typeof ROLES)[keyof typeof ROLES];
