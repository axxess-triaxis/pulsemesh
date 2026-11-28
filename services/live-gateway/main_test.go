package main

import (
	"testing"
)

func TestBroadcastDeliversMessageToConnectedClient(t *testing.T) {
	h := newHub()
	c := &client{send: make(chan []byte, 1)}
	h.add(c)

	h.broadcast([]byte(`{"eventType":"incident.submitted"}`))

	select {
	case message := <-c.send:
		if string(message) != `{"eventType":"incident.submitted"}` {
			t.Fatalf("unexpected broadcast: %s", message)
		}
	default:
		t.Fatal("expected message in client queue")
	}
}

func TestBroadcastDropsClientWithFullQueue(t *testing.T) {
	h := newHub()
	c := &client{send: make(chan []byte, 1)}
	c.send <- []byte("already queued")
	h.add(c)

	h.broadcast([]byte("next message"))

	h.mu.RLock()
	_, connected := h.clients[c]
	h.mu.RUnlock()
	if connected {
		t.Fatal("client with a full queue should be removed")
	}
}
