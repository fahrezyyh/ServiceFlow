import { Component, Directive, inject, input, output, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatSnackBar } from '@angular/material/snack-bar';
import { errorMessage } from './api';

@Directive()
export abstract class Screen {
  readonly loading = signal(false);
  readonly saving = signal(false);
  readonly error = signal('');
  protected readonly snack = inject(MatSnackBar);

  protected async load(action: () => Promise<void>) {
    this.error.set('');
    this.loading.set(true);
    try { await action(); }
    catch (error) { this.error.set(errorMessage(error)); }
    finally { this.loading.set(false); }
  }

  protected async save(action: () => Promise<void>, message: string, confirmation?: string) {
    if (this.saving() || (confirmation && !window.confirm(confirmation))) return;
    this.error.set('');
    this.saving.set(true);
    try { await action(); this.snack.open(message, 'Dismiss', { duration: 3500 }); }
    catch (error) {
      this.error.set(errorMessage(error));
      this.snack.open(this.error(), 'Dismiss', { duration: 6000 });
    }
    finally { this.saving.set(false); }
  }
}

@Component({
  selector: 'sf-feedback', imports: [MatButtonModule],
  template: `
    @if (error()) {
      <div class="error-banner" role="alert">{{error()}}
        @if (retryable()) { <button mat-button (click)="retry.emit()">Retry</button> }
      </div>
    }
    @if (loading()) { <div class="loading" role="status"><span></span> Loading data…</div> }
  `
})
export class Feedback {
  readonly error = input('');
  readonly loading = input(false);
  readonly retryable = input(false);
  readonly retry = output<void>();
}

@Component({
  selector: 'sf-pager', imports: [MatButtonModule],
  template: `
    @if (total() > 0) {
      <nav class="pager" aria-label="Pagination">
        <span>{{(page()-1)*size()+1}}–{{end()}} of {{total()}}</span>
        <button mat-button [disabled]="page() === 1" (click)="change.emit(page()-1)">Previous</button>
        <button mat-button [disabled]="page()*size() >= total()" (click)="change.emit(page()+1)">Next</button>
      </nav>
    }
  `
})
export class Pager {
  readonly page = input(1);
  readonly size = input(20);
  readonly total = input(0);
  readonly change = output<number>();
  end() { return Math.min(this.page()*this.size(), this.total()); }
}
