import { AccordionModule } from 'primeng/accordion';
import { ButtonModule } from 'primeng/button';
import { CardModule } from 'primeng/card';
import { CheckboxModule } from 'primeng/checkbox';
import { ChipModule } from 'primeng/chip';
import { DatePickerModule } from 'primeng/datepicker';
import { DialogModule } from 'primeng/dialog';
import { DividerModule } from 'primeng/divider';
import { FileUpload } from 'primeng/fileupload';
import { GalleriaModule } from 'primeng/galleria';
import { IconFieldModule } from 'primeng/iconfield';
import { InputIconModule } from 'primeng/inputicon';
import { InputMaskModule } from 'primeng/inputmask';
import { InputNumberModule } from 'primeng/inputnumber';
import { InputTextModule } from 'primeng/inputtext';
import { ListboxModule } from 'primeng/listbox';
import { MessageModule } from 'primeng/message';
import { MultiSelectModule } from 'primeng/multiselect';
import { PasswordModule } from 'primeng/password';
import { ProgressBarModule } from 'primeng/progressbar';
import { RadioButtonModule } from 'primeng/radiobutton';
import { SelectModule } from 'primeng/select';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import { TextareaModule } from 'primeng/textarea';
import { ToolbarModule } from 'primeng/toolbar';
import { TooltipModule } from 'primeng/tooltip';

export const PRIMENG_UI_IMPORTS = [
  ButtonModule,
  CardModule,
  TagModule,
  ToolbarModule,
  AccordionModule,
  DialogModule,
  DividerModule,
  TooltipModule,
  TableModule,
  SelectModule,
  MultiSelectModule,
  DatePickerModule,
  InputNumberModule,
  CheckboxModule,
  InputTextModule,
  InputMaskModule,
  IconFieldModule,
  InputIconModule,
  ListboxModule,
  TextareaModule,
  MessageModule,
  ChipModule,
  PasswordModule,
  ProgressBarModule,
  RadioButtonModule,
  FileUpload,
  GalleriaModule,
] as const;
