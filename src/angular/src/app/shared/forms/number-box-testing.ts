/**
 * A PrimeNG number box driven the way a seller drives it — for specs.
 *
 * <p><b>Why a spec may not simply write the field.</b> `field.value.set(0)` followed by `submit()`
 * goes round the control altogether, and the control is where a typed figure can change:
 * `InputNumber` acts on what is in the box as focus leaves it and on Enter, and at both moments it
 * replaces a figure outside its `min`/`max` with the bound and tells the form the bound. A spec
 * that wrote the field said "0 is refused" for a dialog that saved ₺0,01 the moment a real key was
 * pressed. What is typed here goes through the control's own `keydown` and `keypress` handlers, so
 * the form holds what the control gave it — whatever that turns out to be.</p>
 *
 * <p>`input` is the `<input>` PrimeNG draws inside `<p-inputnumber>`: find it by the box's
 * `inputId`.</p>
 */
export function numberBox(input: HTMLInputElement) {
  return {
    /**
     * Puts the caret in the box, selects whatever it holds and types `text` over it, a key at a
     * time: digits, and the decimal sign of the box's locale.
     */
    type(text: string): void {
      input.focus();
      input.setSelectionRange(0, input.value.length);

      for (const key of text) press(input, key, key.charCodeAt(0));
    },

    /** Empties the box: whatever it holds selected, then Backspace. */
    clear(): void {
      input.focus();
      input.setSelectionRange(0, input.value.length);

      press(input, 'Backspace', 8);
    },

    /**
     * Enter in the box. The control's own answer to the key and nothing more: a browser goes on to
     * submit the form, which a spec does by pressing the form's own button.
     */
    enter(): void {
      press(input, 'Enter', 13);
    },

    /** Focus leaves the box: a tap on a button, or Tab. */
    leave(): void {
      if (input.ownerDocument.activeElement === input) input.blur();
      else input.dispatchEvent(new FocusEvent('blur'));
    },
  };
}

/**
 * One key, as the three events a browser raises for it. `keypress` carries the character code:
 * that is the event the number box reads a typed character from.
 */
function press(input: HTMLInputElement, key: string, code: number): void {
  // `keyCode` and `which` are deprecated, and they are what the number box reads
  // (`event.which || event.keyCode`): a spec that left them out would type into a box that hears
  // nothing.
  /* eslint-disable @typescript-eslint/no-deprecated */
  const init: KeyboardEventInit = {
    key,
    keyCode: code,
    which: code,
    bubbles: true,
    cancelable: true,
  };
  /* eslint-enable @typescript-eslint/no-deprecated */

  input.dispatchEvent(new KeyboardEvent('keydown', init));
  input.dispatchEvent(new KeyboardEvent('keypress', { ...init, charCode: code }));
  input.dispatchEvent(new KeyboardEvent('keyup', init));
}
