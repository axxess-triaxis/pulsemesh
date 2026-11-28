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
  private readonly submittedIncidents = new Map<string, Incident>();
  private readonly submittedIncidentIds: string[] = [];
  private loadRequestId = 0;

  title = '';
  description = '';
  severity = 'medium';

  ngOnInit(): void {
    this.loadIncidents();
  }

  loadIncidents(): void {
    const requestId = ++this.loadRequestId;
    this.loading.set(true);
    this.error.set('');
    this.http.get<Incident[]>(this.apiUrl).subscribe({
      next: (incidents) => {
        if (requestId === this.loadRequestId) {
          const savedIds = new Set(this.submittedIncidents.keys());
          const fetched = incidents.filter((incident) => !savedIds.has(incident.id));
          this.incidents.set([
            ...this.submittedIncidentIds
              .map((id) => this.submittedIncidents.get(id))
              .filter((incident): incident is Incident => incident !== undefined),
            ...fetched,
          ]);
          this.loading.set(false);
        }
      },
      error: () => {
        if (requestId === this.loadRequestId) {
          this.error.set('Incident service is unavailable. Check that the local stack is running.');
          this.loading.set(false);
        }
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
        this.submittedIncidents.set(incident.id, incident);
        const existingIndex = this.submittedIncidentIds.indexOf(incident.id);
        if (existingIndex >= 0) {
          this.submittedIncidentIds.splice(existingIndex, 1);
        }
        this.submittedIncidentIds.unshift(incident.id);
        this.incidents.update((incidents) => [
          incident,
          ...incidents.filter((existing) => existing.id !== incident.id),
        ]);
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
