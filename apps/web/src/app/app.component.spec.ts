import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { AppComponent } from './app.component';

describe('AppComponent', () => {
  let http: HttpTestingController;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [AppComponent],
      providers: [provideHttpClient(), provideHttpClientTesting()],
    }).compileComponents();
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('loads the incident feed and renders an empty state', () => {
    const fixture = TestBed.createComponent(AppComponent);
    fixture.detectChanges();

    http.expectOne('http://localhost:8080/api/v1/incidents').flush([]);
    fixture.detectChanges();

    expect(fixture.nativeElement.textContent).toContain('No incidents yet');
  });

  it('adds a submitted incident to the feed after the API accepts it', () => {
    const fixture = TestBed.createComponent(AppComponent);
    const component = fixture.componentInstance;
    fixture.detectChanges();
    http.expectOne('http://localhost:8080/api/v1/incidents').flush([]);
    component.title = 'Synthetic incident';
    component.description = 'No real incident data.';

    component.submitIncident();
    const request = http.expectOne('http://localhost:8080/api/v1/incidents');
    expect(request.request.method).toBe('POST');
    request.flush({
      id: 'incident-1',
      title: 'Synthetic incident',
      description: 'No real incident data.',
      severity: 'medium',
      status: 'open',
      createdAt: '2026-01-15T10:30:00Z',
    });

    expect(component.incidents().length).toBe(1);
    expect(component.submitted()).toContain('Incident saved');
  });

  it('keeps a submitted incident when a pending feed load completes afterward', () => {
    const fixture = TestBed.createComponent(AppComponent);
    const component = fixture.componentInstance;
    fixture.detectChanges();
    const initialLoad = http.expectOne('http://localhost:8080/api/v1/incidents');

    component.title = 'Submission during refresh';
    component.description = 'The refresh started before this submission.';
    component.submitIncident();
    const submission = http.expectOne('http://localhost:8080/api/v1/incidents');
    const savedIncident = {
      id: 'incident-1',
      title: 'Submission during refresh',
      description: 'The refresh started before this submission.',
      severity: 'medium',
      status: 'open',
      createdAt: '2026-01-15T10:30:00Z',
    };
    submission.flush(savedIncident);

    initialLoad.flush([]);

    expect(component.incidents()).toEqual([savedIncident]);
  });

  it('ignores an older feed response after a newer refresh', () => {
    const fixture = TestBed.createComponent(AppComponent);
    const component = fixture.componentInstance;
    fixture.detectChanges();
    const olderLoad = http.expectOne('http://localhost:8080/api/v1/incidents');

    component.loadIncidents();
    const newerLoad = http.expectOne('http://localhost:8080/api/v1/incidents');
    const newIncident = {
      id: 'incident-new',
      title: 'Newest feed',
      description: 'Returned by the newest refresh.',
      severity: 'low',
      status: 'open',
      createdAt: '2026-01-16T10:30:00Z',
    };

    newerLoad.flush([newIncident]);
    olderLoad.flush([]);

    expect(component.incidents()).toEqual([newIncident]);
  });
});
