use chrono::{DateTime, Utc};
use rdkafka::{
    config::ClientConfig,
    consumer::{CommitMode, Consumer, StreamConsumer},
    error::{KafkaError, RDKafkaErrorCode},
    message::Message,
    producer::{FutureProducer, FutureRecord},
};
use serde::Deserialize;
use std::{env, time::Duration};
use uuid::Uuid;

const MAX_RAW_PAYLOAD_BYTES: usize = 64 * 1024;
const MAX_REJECTION_ERROR_BYTES: usize = 16 * 1024;
const MAX_PRODUCER_MESSAGE_BYTES: usize = 2 * 1024 * 1024;
const RECEIVE_RETRY_MIN: Duration = Duration::from_millis(250);
const RECEIVE_RETRY_MAX: Duration = Duration::from_secs(5);

#[derive(Debug, Deserialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
struct IncidentEvent {
    event_id: Uuid,
    event_type: String,
    schema_version: u32,
    occurred_at: DateTime<Utc>,
    correlation_id: String,
    tenant_id: String,
    payload: IncidentPayload,
}

#[derive(Debug, Deserialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
struct IncidentPayload {
    incident_id: Uuid,
    title: String,
    description: String,
    severity: String,
    status: String,
}

fn required_env(key: &str, fallback: &str) -> String {
    env::var(key).unwrap_or_else(|_| fallback.to_owned())
}

fn quarantine_topic_for(dead_letter_topic: &str) -> String {
    format!("{dead_letter_topic}.quarantine")
}

fn v2_topic_is_separate(
    legacy_topic: &str,
    v2_topic: &str,
    input_topic: &str,
    output_topic: &str,
) -> bool {
    v2_topic != legacy_topic
        && v2_topic != quarantine_topic_for(legacy_topic)
        && v2_topic != input_topic
        && v2_topic != output_topic
}

fn validate(event: &IncidentEvent) -> Result<(), &'static str> {
    if event.event_type != "incident.submitted" || event.schema_version != 1 {
        return Err("unsupported event type or schema version");
    }
    if event.correlation_id.is_empty()
        || event.correlation_id.chars().count() > 128
        || event.tenant_id.is_empty()
        || event.tenant_id.chars().count() > 128
    {
        return Err("correlationId and tenantId must be between 1 and 128 characters");
    }
    if event.payload.title.trim().is_empty() || event.payload.title.chars().count() > 160 {
        return Err("incident title must be between 1 and 160 characters");
    }
    if event.payload.description.trim().is_empty() || event.payload.description.chars().count() > 10000 {
        return Err("incident description must be between 1 and 10000 characters");
    }
    if !["low", "medium", "high", "critical"].contains(&event.payload.severity.as_str()) {
        return Err("unsupported incident severity");
    }
    if event.payload.status != "open" {
        return Err("submitted incidents must start open");
    }
    Ok(())
}

#[cfg(test)]
mod tests {
    use super::*;

    fn sample_event() -> IncidentEvent {
        IncidentEvent {
            event_id: Uuid::new_v4(),
            event_type: "incident.submitted".to_owned(),
            schema_version: 1,
            occurred_at: Utc::now(),
            correlation_id: "correlation".to_owned(),
            tenant_id: "demo-tenant".to_owned(),
            payload: IncidentPayload {
                incident_id: Uuid::new_v4(),
                title: "Synthetic incident".to_owned(),
                description: "Synthetic test data.".to_owned(),
                severity: "medium".to_owned(),
                status: "open".to_owned(),
            },
        }
    }

    #[test]
    fn accepts_a_valid_submitted_event() {
        assert!(validate(&sample_event()).is_ok());
    }

    #[test]
    fn rejects_unknown_severity() {
        let mut event = sample_event();
        event.payload.severity = "urgent".to_owned();

        assert_eq!(validate(&event), Err("unsupported incident severity"));
    }

    #[test]
    fn dead_letter_payload_is_bounded_for_large_input() {
        let payload = vec![b'\\'; MAX_RAW_PAYLOAD_BYTES * 10];
        let (_, _, _, rejected) = dead_letter_events(
            "pulsemesh.incidents.v1",
            0,
            42,
            "malformed",
            &payload,
        );
        let event: serde_json::Value = serde_json::from_str(&rejected).unwrap();
        let rejection_payload = &event["payload"];

        assert_eq!(rejection_payload["rawPayloadBytes"], payload.len());
        assert_eq!(rejection_payload["rawPayloadTruncated"], true);
        assert!(rejection_payload["rawPayload"].as_str().unwrap().len() <= MAX_RAW_PAYLOAD_BYTES * 2);
        assert!(rejected.len() < 1024 * 1024);
    }

    #[test]
    fn legacy_rejection_preserves_full_payload() {
        let payload = vec![b'x'; MAX_RAW_PAYLOAD_BYTES + 1];
        let (_, legacy, _, _) = dead_letter_events("source", 0, 7, "malformed", &payload);
        let legacy: serde_json::Value = serde_json::from_str(&legacy).unwrap();

        assert_eq!(
            legacy["payload"]["rawPayload"].as_str().unwrap().len(),
            payload.len()
        );
    }

    #[test]
    fn v2_rejection_bounds_error_and_envelope_size() {
        let payload = vec![b'\\'; MAX_RAW_PAYLOAD_BYTES * 10];
        let error = "\0".repeat(MAX_REJECTION_ERROR_BYTES * 10);
        let (_, _, _, current) =
            dead_letter_events("source", 0, 7, &error, &payload);
        let current: serde_json::Value = serde_json::from_str(&current).unwrap();
        let rejection_payload = &current["payload"];
        let bounded_error = rejection_payload["error"].as_str().unwrap();

        assert!(bounded_error.len() <= MAX_REJECTION_ERROR_BYTES);
        assert!(bounded_error.ends_with("...[truncated]"));
        assert!(serde_json::to_vec(&current).unwrap().len() < 1024 * 1024);
    }

    #[test]
    fn v2_topic_cannot_collide_with_reserved_topics() {
        assert!(!v2_topic_is_separate(
            "rejected.v1",
            "rejected.v1",
            "submitted",
            "validated"
        ));
        assert!(!v2_topic_is_separate(
            "rejected.v1",
            "rejected.v1.quarantine",
            "submitted",
            "validated"
        ));
        assert!(!v2_topic_is_separate(
            "rejected.v1",
            "submitted",
            "submitted",
            "validated"
        ));
        assert!(!v2_topic_is_separate(
            "rejected.v1",
            "validated",
            "submitted",
            "validated"
        ));
        assert!(v2_topic_is_separate(
            "rejected.v1",
            "rejected.v2",
            "submitted",
            "validated"
        ));
    }

    #[test]
    fn only_oversized_legacy_rejections_fall_back_to_quarantine() {
        assert!(is_message_too_large_error(&KafkaError::MessageProduction(
            RDKafkaErrorCode::MessageSizeTooLarge
        )));
        assert!(!is_message_too_large_error(&KafkaError::MessageProduction(
            RDKafkaErrorCode::BrokerTransportFailure
        )));
    }

    #[test]
    fn generated_rejection_contains_all_contract_fields() {
        let (_, legacy, _, current) = dead_letter_events("source", 0, 7, "malformed", b"bad");
        let legacy: serde_json::Value = serde_json::from_str(&legacy).unwrap();
        let current: serde_json::Value = serde_json::from_str(&current).unwrap();

        assert_eq!(legacy["eventType"], "incident.rejected");
        assert_eq!(legacy["schemaVersion"], 1);
        assert!(legacy["eventId"].as_str().is_some());
        assert!(legacy["payload"].get("rawPayloadBytes").is_none());
        assert_eq!(current["eventType"], "incident.rejected");
        assert_eq!(current["schemaVersion"], 2);
        assert!(current["eventId"].as_str().is_some());
        assert_eq!(current["payload"]["rawPayloadBytes"], 3);
        assert_eq!(current["payload"]["rawPayloadTruncated"], false);
        assert_eq!(current["payload"]["sourceTopic"], "source");
        assert_eq!(current["payload"]["sourcePartition"], 0);
        assert_eq!(current["payload"]["sourceOffset"], 7);
        assert_eq!(current["payload"]["error"], "malformed");
        assert_eq!(current["payload"]["rawPayload"], "bad");
    }
}

fn dead_letter_events(
    topic: &str,
    partition: i32,
    offset: i64,
    error: &str,
    payload: &[u8],
) -> (String, String, String, String) {
    let source_position = format!("{topic}/{partition}/{offset}");
    let legacy_event_id = Uuid::new_v5(&Uuid::NAMESPACE_URL, source_position.as_bytes());
    let current_position = format!("{source_position}/v2");
    let current_event_id = Uuid::new_v5(&Uuid::NAMESPACE_URL, current_position.as_bytes());
    let raw_payload_len = payload.len();
    let legacy_raw_payload = String::from_utf8_lossy(payload).into_owned();
    let current_error = bounded_error(error);
    let current_raw_payload = if raw_payload_len > MAX_RAW_PAYLOAD_BYTES {
        String::from_utf8_lossy(&payload[..MAX_RAW_PAYLOAD_BYTES]).into_owned()
    } else {
        String::from_utf8_lossy(payload).into_owned()
    };
    let legacy_event = serde_json::json!({
        "eventId": legacy_event_id,
        "eventType": "incident.rejected",
        "schemaVersion": 1,
        "occurredAt": Utc::now(),
        "correlationId": source_position.clone(),
        "payload": {
            "sourceTopic": topic,
            "sourcePartition": partition,
            "sourceOffset": offset,
            "error": error,
            "rawPayload": legacy_raw_payload
        }
    });
    let current_event = serde_json::json!({
        "eventId": current_event_id,
        "eventType": "incident.rejected",
        "schemaVersion": 2,
        "occurredAt": Utc::now(),
        "correlationId": source_position,
        "payload": {
            "sourceTopic": topic,
            "sourcePartition": partition,
            "sourceOffset": offset,
            "error": current_error,
            "rawPayload": current_raw_payload,
            "rawPayloadBytes": raw_payload_len,
            "rawPayloadTruncated": raw_payload_len > MAX_RAW_PAYLOAD_BYTES
        }
    });
    (
        legacy_event_id.to_string(),
        legacy_event.to_string(),
        current_event_id.to_string(),
        current_event.to_string(),
    )
}

fn bounded_error(error: &str) -> String {
    const TRUNCATION_MARKER: &str = "...[truncated]";
    if error.len() <= MAX_REJECTION_ERROR_BYTES {
        return error.to_owned();
    }

    let mut prefix_len = MAX_REJECTION_ERROR_BYTES - TRUNCATION_MARKER.len();
    while !error.is_char_boundary(prefix_len) {
        prefix_len -= 1;
    }
    format!("{}{TRUNCATION_MARKER}", &error[..prefix_len])
}

async fn publish(
    producer: &FutureProducer,
    topic: &str,
    key: &str,
    payload: &str,
) -> Result<(), KafkaError> {
    producer
        .send(
            FutureRecord::to(topic).key(key).payload(payload),
            Duration::from_secs(10),
        )
        .await
        .map(|_| ())
        .map_err(|(error, _)| error)
}

async fn publish_bytes(
    producer: &FutureProducer,
    topic: &str,
    key: &str,
    payload: &[u8],
) -> Result<(), KafkaError> {
    producer
        .send(
            FutureRecord::to(topic).key(key).payload(payload),
            Duration::from_secs(10),
        )
        .await
        .map(|_| ())
        .map_err(|(error, _)| error)
}

async fn publish_rejection_or_quarantine(
    producer: &FutureProducer,
    legacy_dead_letter_topic: &str,
    current_dead_letter_topic: &str,
    legacy_key: &str,
    legacy_rejected: &str,
    current_key: &str,
    current_rejected: &str,
    payload: &[u8],
    quarantine_original: bool,
) -> Result<(), KafkaError> {
    let quarantine_topic = quarantine_topic_for(legacy_dead_letter_topic);
    let legacy_quarantined = match publish(producer, legacy_dead_letter_topic, legacy_key, legacy_rejected).await {
        Ok(()) => false,
        Err(error) if is_message_too_large_error(&error) => {
            publish_bytes(producer, &quarantine_topic, legacy_key, payload).await?;
            true
        }
        Err(error) => return Err(error),
    };
    publish(producer, current_dead_letter_topic, current_key, current_rejected).await?;
    if quarantine_original && !legacy_quarantined {
        publish_bytes(producer, &quarantine_topic, current_key, payload).await?;
    }
    Ok(())
}

fn is_message_too_large_error(error: &KafkaError) -> bool {
    matches!(
        error,
        KafkaError::MessageProduction(RDKafkaErrorCode::MessageSizeTooLarge)
            | KafkaError::Global(RDKafkaErrorCode::MessageSizeTooLarge)
    )
}

fn is_transient_receive_error(error: &KafkaError) -> bool {
    match error {
        KafkaError::MessageConsumption(code) => matches!(
            code,
            RDKafkaErrorCode::BrokerTransportFailure
                | RDKafkaErrorCode::AllBrokersDown
                | RDKafkaErrorCode::OperationTimedOut
                | RDKafkaErrorCode::TimedOutQueue
                | RDKafkaErrorCode::MessageTimedOut
                | RDKafkaErrorCode::Resolve
        ),
        KafkaError::Global(code) => matches!(
            code,
            RDKafkaErrorCode::BrokerTransportFailure
                | RDKafkaErrorCode::AllBrokersDown
                | RDKafkaErrorCode::OperationTimedOut
                | RDKafkaErrorCode::TimedOutQueue
                | RDKafkaErrorCode::MessageTimedOut
                | RDKafkaErrorCode::Resolve
        ),
        _ => false,
    }
}

#[tokio::main]
async fn main() -> Result<(), Box<dyn std::error::Error>> {
    let brokers = required_env("KAFKA_BROKERS", "localhost:9092");
    let input_topic = required_env("INPUT_TOPIC", "pulsemesh.incidents.v1");
    let output_topic = required_env("OUTPUT_TOPIC", "pulsemesh.incidents.validated.v1");
    let dead_letter_topic = required_env("DEAD_LETTER_TOPIC", "pulsemesh.incidents.invalid.v1");
    let current_dead_letter_topic = required_env("DEAD_LETTER_TOPIC_V2", "pulsemesh.incidents.invalid.v2");
    let group = required_env("CONSUMER_GROUP", "pulsemesh-stream-processor");
    if !v2_topic_is_separate(
        &dead_letter_topic,
        &current_dead_letter_topic,
        &input_topic,
        &output_topic,
    ) {
        return Err(std::io::Error::new(
            std::io::ErrorKind::InvalidInput,
            "DEAD_LETTER_TOPIC_V2 must differ from DEAD_LETTER_TOPIC, its quarantine topic, INPUT_TOPIC, and OUTPUT_TOPIC",
        )
        .into());
    }

    let consumer: StreamConsumer = ClientConfig::new()
        .set("bootstrap.servers", &brokers)
        .set("group.id", &group)
        .set("enable.auto.commit", "false")
        .set("auto.offset.reset", "earliest")
        .create()?;
    let producer: FutureProducer = ClientConfig::new()
        .set("bootstrap.servers", &brokers)
        .set("message.timeout.ms", "10000")
        .set("message.max.bytes", MAX_PRODUCER_MESSAGE_BYTES.to_string())
        .set("acks", "all")
        .set("enable.idempotence", "true")
        .create()?;
    consumer.subscribe(&[&input_topic])?;
    eprintln!("stream processor consuming {input_topic}");

    let mut receive_backoff = RECEIVE_RETRY_MIN;
    loop {
        let message = match consumer.recv().await {
            Ok(message) => {
                receive_backoff = RECEIVE_RETRY_MIN;
                message
            }
            Err(error) if is_transient_receive_error(&error) => {
                eprintln!("transient Kafka receive error: {error}; retrying in {receive_backoff:?}");
                tokio::time::sleep(receive_backoff).await;
                receive_backoff = (receive_backoff * 2).min(RECEIVE_RETRY_MAX);
                continue;
            }
            Err(error) => return Err(error.into()),
        };
        let payload = message.payload().unwrap_or_default();
        let parsed: Result<IncidentEvent, _> = serde_json::from_slice(payload);
        let event = match parsed {
            Ok(event) => event,
            Err(error) => {
                let (legacy_key, legacy_rejected, current_key, current_rejected) = dead_letter_events(
                    &input_topic,
                    message.partition(),
                    message.offset(),
                    &error.to_string(),
                    payload,
                );
                publish_rejection_or_quarantine(
                    &producer,
                    &dead_letter_topic,
                    &current_dead_letter_topic,
                    &legacy_key,
                    &legacy_rejected,
                    &current_key,
                    &current_rejected,
                    payload,
                    payload.len() > MAX_RAW_PAYLOAD_BYTES,
                ).await?;
                consumer.commit_message(&message, CommitMode::Async)?;
                continue;
            }
        };
        if let Err(error) = validate(&event) {
            let (legacy_key, legacy_rejected, current_key, current_rejected) = dead_letter_events(
                &input_topic,
                message.partition(),
                message.offset(),
                error,
                payload,
            );
            publish_rejection_or_quarantine(
                &producer,
                &dead_letter_topic,
                &current_dead_letter_topic,
                &legacy_key,
                &legacy_rejected,
                &current_key,
                &current_rejected,
                payload,
                payload.len() > MAX_RAW_PAYLOAD_BYTES,
            ).await?;
            consumer.commit_message(&message, CommitMode::Async)?;
            continue;
        }
        let output = serde_json::json!({
            "eventId": event.event_id,
            "eventType": "incident.validated",
            "schemaVersion": 1,
            "occurredAt": event.occurred_at,
            "correlationId": event.correlation_id,
            "tenantId": event.tenant_id,
            "payload": {
                "incidentId": event.payload.incident_id,
                "title": event.payload.title,
                "description": event.payload.description,
                "severity": event.payload.severity,
                "status": event.payload.status
            }
        });
        let key = event.payload.incident_id.to_string();
        let output_payload = output.to_string();
        publish(&producer, &output_topic, &key, &output_payload).await?;
        consumer.commit_message(&message, CommitMode::Async)?;
    }
}
