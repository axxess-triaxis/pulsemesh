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
});
