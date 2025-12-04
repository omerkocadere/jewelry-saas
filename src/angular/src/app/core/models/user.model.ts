export interface User {
  id: number;
  email: string;
  firstName: string;
  lastName: string;
  fullName: string;
  analisionId?: number;
  roles: string[];
  permissions: string[];
  created: string;
  isActive: boolean;
  isDeleted: boolean;
}
