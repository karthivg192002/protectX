import { Component, OnInit, computed, inject, input, output, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { NzFormModule } from 'ng-zorro-antd/form';
import { NzInputModule } from 'ng-zorro-antd/input';
import { NzRadioModule } from 'ng-zorro-antd/radio';
import { NzSelectModule } from 'ng-zorro-antd/select';
import { NzTagModule } from 'ng-zorro-antd/tag';
import { AssetResponse } from '../../core/api/types';
import { valid } from '../../shared/forms';
import { ASSET_TYPES, CLASSIFICATIONS, CRITICALITIES } from '../../shared/labels';
import { TagSearch } from './tag-search';

export interface AssetFormValue {
  type: string;
  name: string;
  identifier: string;
  criticality: number;
  classification: string | null;
  tags: string[];
}

export const MAX_TAGS = 20;
export const MAX_TAG_LENGTH = 50;

/**
 * Fields of an asset (spec 002). Type and identifier can only be set when registering: a different identifier is a
 * different asset. The API checks and normalises everything again.
 */
@Component({
  selector: 'pz-asset-form',
  imports: [ReactiveFormsModule, NzButtonModule, NzFormModule, NzInputModule, NzRadioModule, NzSelectModule, NzTagModule],
  template: `
    <form nz-form nzLayout="vertical" class="max-w-2xl rounded-pz border border-line bg-surface p-6" [formGroup]="form" (ngSubmit)="submit()">
      @if (!asset()) {
        <nz-form-item>
          <nz-form-label nzFor="asset-type" nzRequired>Type</nz-form-label>
          <nz-form-control nzErrorTip="Choose a type.">
            <nz-select nzId="asset-type" formControlName="type" nzShowSearch nzPlaceHolder="Choose a type">
              @for (t of types; track t.value) {
                <nz-option [nzValue]="t.value" [nzLabel]="t.label" />
              }
            </nz-select>
          </nz-form-control>
        </nz-form-item>
        <nz-form-item>
          <nz-form-label nzFor="asset-identifier" nzRequired>Identifier</nz-form-label>
          <nz-form-control nzErrorTip="Enter the identifier (up to 500 characters)." [nzExtra]="identifierHelp">
            <input nz-input id="asset-identifier" formControlName="identifier" autocomplete="off" spellcheck="false" [placeholder]="example()" />
          </nz-form-control>
          <ng-template #identifierHelp>It is stored in a normal form and cannot be changed later. Registering does not allow scanning.</ng-template>
        </nz-form-item>
      }
      <nz-form-item>
        <nz-form-label nzFor="asset-name" nzRequired>Name</nz-form-label>
        <nz-form-control nzErrorTip="Enter a name (up to 200 characters).">
          <input nz-input id="asset-name" formControlName="name" autocomplete="off" />
        </nz-form-control>
      </nz-form-item>
      <nz-form-item>
        <fieldset class="m-0 border-0 p-0">
          <legend class="mb-2 text-sm">Criticality: how bad it would be to lose or misuse this asset</legend>
          <nz-radio-group formControlName="criticality">
            @for (c of criticalities; track c.value) {
              <label nz-radio-button [nzValue]="c.value">{{ c.label }}</label>
            }
          </nz-radio-group>
        </fieldset>
      </nz-form-item>
      <nz-form-item>
        <nz-form-label nzFor="asset-classification">Classification</nz-form-label>
        <nz-form-control>
          <nz-select nzId="asset-classification" formControlName="classification" nzAllowClear nzPlaceHolder="Not classified">
            @for (c of classifications; track c.value) {
              <nz-option [nzValue]="c.value" [nzLabel]="c.label" />
            }
          </nz-select>
        </nz-form-control>
      </nz-form-item>
      <nz-form-item>
        <nz-form-label nzFor="asset-tags">Tags</nz-form-label>
        <nz-form-control [nzExtra]="tagHelp">
          <input
            nz-input
            id="asset-tags"
            autocomplete="off"
            list="asset-tag-options"
            [attr.maxlength]="maxTagLength"
            [value]="draft()"
            [attr.aria-describedby]="tagList().length ? 'asset-tag-list' : null"
            (input)="typing($event)"
            (keydown)="tagKey($event)"
            (focus)="tags.search(draft())"
            (blur)="addDraft()"
          />
          <datalist id="asset-tag-options">
            @for (t of tags.options(); track t.name) {
              <option [value]="t.name"></option>
            }
          </datalist>
          <ng-template #tagHelp>Press Enter or a comma after each tag. Case is ignored; at most {{ maxTags }}.</ng-template>
        </nz-form-control>
        @if (tagList().length) {
          <ul id="asset-tag-list" class="m-0 mt-2 flex list-none flex-wrap gap-2 p-0" aria-label="Tags of this asset">
            @for (t of tagList(); track t) {
              <li>
                <nz-tag class="m-0 inline-flex items-center">
                  {{ t }}
                  <button type="button" class="ml-1 inline-flex size-6 cursor-pointer items-center justify-center rounded border-0 bg-transparent text-ink" [attr.aria-label]="'Remove tag ' + t" (click)="removeTag(t)">×</button>
                </nz-tag>
              </li>
            }
          </ul>
        }
        @if (tagError(); as e) {
          <p class="m-0 mt-1 text-critical" role="alert">{{ e }}</p>
        }
      </nz-form-item>
      <div class="flex gap-3">
        <button nz-button nzType="primary" type="submit" [nzLoading]="busy()">{{ asset() ? 'Save changes' : 'Register' }}</button>
        <button nz-button type="button" (click)="cancelled.emit()">Cancel</button>
      </div>
    </form>
  `,
})
export class AssetFormComponent implements OnInit {
  readonly asset = input<AssetResponse | null>(null);
  readonly busy = input(false);
  readonly saved = output<AssetFormValue>();
  readonly cancelled = output<void>();

  protected readonly types = ASSET_TYPES;
  protected readonly criticalities = CRITICALITIES;
  protected readonly classifications = CLASSIFICATIONS;
  protected readonly maxTags = MAX_TAGS;
  protected readonly maxTagLength = MAX_TAG_LENGTH;
  protected readonly tags = new TagSearch();

  private readonly fb = inject(NonNullableFormBuilder);
  protected readonly form = this.fb.group({
    type: ['', Validators.required],
    identifier: ['', [Validators.required, Validators.maxLength(500), Validators.pattern(/.*\S.*/)]],
    name: ['', [Validators.required, Validators.maxLength(200), Validators.pattern(/.*\S.*/)]],
    criticality: [3],
    classification: [null as string | null],
    tags: this.fb.control<string[]>([]),
  });

  protected readonly draft = signal('');
  protected readonly tagError = signal<string | null>(null);
  protected readonly tagList = toSignal(this.form.controls.tags.valueChanges, { initialValue: [] as string[] });
  private searching?: ReturnType<typeof setTimeout>;

  private readonly selectedType = toSignal(this.form.controls.type.valueChanges, { initialValue: '' });
  protected readonly example = computed(() => ASSET_TYPES.find((t) => t.value === this.selectedType())?.example ?? '');

  ngOnInit(): void {
    const asset = this.asset();
    if (asset) {
      this.form.patchValue({
        type: asset.type, identifier: asset.identifier, name: asset.name, criticality: Number(asset.criticality),
        classification: asset.classification, tags: [...asset.tags],
      });
    }
  }

  protected typing(event: Event): void {
    const text = (event.target as HTMLInputElement).value;
    if (text.includes(',')) {
      for (const part of text.split(',')) this.add(part);
      this.draft.set('');
      (event.target as HTMLInputElement).value = '';
      return;
    }
    this.draft.set(text);
    clearTimeout(this.searching);
    this.searching = setTimeout(() => void this.tags.search(text), 250);
  }

  protected tagKey(event: KeyboardEvent): void {
    // Enter adds the tag; with nothing typed it sends the form as usual.
    if (event.key === 'Enter' && this.draft().trim()) {
      event.preventDefault();
      this.addDraft();
    }
  }

  protected addDraft(): void {
    if (this.add(this.draft())) this.draft.set('');
  }

  protected removeTag(tag: string): void {
    this.tagError.set(null);
    this.form.controls.tags.setValue(this.form.controls.tags.value.filter((t) => t !== tag));
  }

  /** Adds a tag in the form the API stores: trimmed, lower case, once. */
  private add(text: string): boolean {
    const tag = text.trim().toLowerCase();
    if (!tag) return true;
    const current = this.form.controls.tags.value;
    if (current.includes(tag)) return true;
    if (current.length >= MAX_TAGS) {
      this.tagError.set(`Use at most ${MAX_TAGS} tags.`);
      return false;
    }
    this.tagError.set(null);
    this.form.controls.tags.setValue([...current, tag]);
    return true;
  }

  protected submit(): void {
    this.addDraft();
    if (this.tagError() || !valid(this.form)) return;
    const v = this.form.getRawValue();
    this.saved.emit({ ...v, name: v.name.trim(), identifier: v.identifier.trim(), tags: v.tags });
  }
}
