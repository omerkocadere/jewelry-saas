export interface PaginatedList<T> {
  items: T[];
  totalCount: number;
  pageNumber: number;
  totalPages: number;
  hasPreviousPage: boolean;
  hasNextPage: boolean;
}

export interface Assignee {
  userId: number;
  userName: string; 
  firstName: string;
  lastName: string;
  email: string;
  fullName: string;
}
