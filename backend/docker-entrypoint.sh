#!/bin/sh
# Trusts the CA certificates copied to /certs (PEM, .pem/.crt) for the TLS connections to SQL Server and MongoDB,
# on top of the system ones, without needing root: .NET reads the bundle pointed to by SSL_CERT_FILE.
set -e
bundle=/tmp/ca-bundle.crt
cat /etc/ssl/certs/ca-certificates.crt > "$bundle"
for cert in /certs/*.pem /certs/*.crt; do
  [ -f "$cert" ] && { echo; cat "$cert"; } >> "$bundle"
done
export SSL_CERT_FILE="$bundle"
exec "$@"
