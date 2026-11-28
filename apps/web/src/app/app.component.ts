import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { DatePipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';

interface Incident {
  id: string;
  title: string;
  description: string;
  severity: string;
  status: string;
  createdAt: string;
}

@Component({
  selector: 'pm-root',
  standalone: true,
  imports: [DatePipe, FormsModule],
  templateUrl: './app.component.html',
})
export class AppComponent implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly apiUrl = 'http://localhost:8080/api/v1/incidents';

  readonly incidents = signal<Incident[]>([]);
  readonly loading = signal(false);
  readonly submitting = signal(false);
  readonly error = signal('');
  readonly submitted = signal('');

  title = '';
  description = '';
  severity = 'medium';

  ngOnInit(): void {
    this.loadIncidents();
  }

  loadIncidents(): void {
    this.loading.set(true);
    this.error.set('');
    this.http.get<Incident[]>(this.apiUrl).subscribe({
      next: (incidents) => {
        this.incidents.set(incidents);
        this.loading.set(false);
      },
      error: () => {
        this.error.set('Incident service is unavailable. Check that the local stack is running.');
        this.loading.set(false);
      },
    });
  }

  submitIncident(): void {
    this.error.set('');
    this.submitted.set('');
    this.submitting.set(true);
    this.http.post<Incident>(this.apiUrl, {
      title: this.title,
      description: this.description,
      severity: this.severity,
    }).subscribe({
      next: (incident) => {
        this.incidents.update((incidents) => [incident, ...incidents]);
        this.title = '';
        this.description = '';
        this.severity = 'medium';
        this.submitted.set('Incident saved. Event delivery to the broker is queued.');
        this.submitting.set(false);
      },
      error: (error: HttpErrorResponse) => {
        this.error.set(error.status === 400
          ? 'Please provide a title, description, and valid severity.'
          : 'Incident could not be submitted. Check the API and try again.');
        this.submitting.set(false);
      },
    });
  }
}
