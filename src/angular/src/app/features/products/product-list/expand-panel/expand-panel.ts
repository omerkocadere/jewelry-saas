import { Component, input } from '@angular/core';

@Component({
  selector: 'app-expand-panel',
  templateUrl: './expand-panel.html',
  styleUrl: './expand-panel.css',
  host: {
    '[class.open]': 'open()',
    '[inert]': '!open()',
    '[style.margin-top]': 'open() ? null : (negateGap() ? "-" + negateGap() : null)',
  },
})
export class ExpandPanel {
  readonly open = input<boolean>(false);
  readonly negateGap = input<string>('');
}
