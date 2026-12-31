import { AbstractControl, FormGroup } from '@angular/forms';

/** Shows the messages of all fields and says whether the form can be sent. */
export function valid(form: FormGroup): boolean {
  if (!form.invalid) return true;
  for (const control of Object.values(form.controls) as AbstractControl[]) {
    control.markAsDirty();
    control.markAsTouched();
    control.updateValueAndValidity({ onlySelf: true });
  }
  form.updateValueAndValidity();
  // Screen reader and keyboard users land on the first field to fix.
  queueMicrotask(() => (document.querySelector('form .ng-invalid input, form input.ng-invalid') as HTMLElement | null)?.focus());
  return false;
}

/** The API's rules for passwords (RegisterRequest, ResetPasswordRequest). */
export const PASSWORD_MIN = 12;
export const PASSWORD_MAX = 128;
