import { MessageModule } from 'primeng/message';
import { ProgressSpinnerModule } from 'primeng/progressspinner';
import { ToastModule } from 'primeng/toast';

export const PRIMENG_FEEDBACK_IMPORTS = [
  ToastModule,
  ProgressSpinnerModule,
  MessageModule,
] as const;
