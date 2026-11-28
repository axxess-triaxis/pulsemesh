# End-to-end tests

Browser tests should exercise the public operator workflow through Angular and
the REST API, not reach into service internals. Keep real network-dependent
checks opt-in and use only synthetic incidents.
