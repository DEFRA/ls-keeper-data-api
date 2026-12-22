# Keeper Data API Runbook

## Service Overview

### What the API does
The Keeper Data API is a .NET 10 ASP.NET Core service that manages livestock keeper and site data for DEFRA. It provides REST endpoints for querying holdings, CPH associations and user accounts, and maintains reference data for livestock management.

Key business functions:
- **Data Query Services**: Provides paginated REST endpoints to search and retrieve party, site and holding information
- **SQLite Read Model Caching**: Periodically downloads SQLite artifacts published by the data bridge and serves the `api/v2` endpoints from the local cache
- **Reference Data**: Serves seeded MongoDB reference data (species, countries, roles, site types, production usages)

> The legacy in-process ETL pipeline (Quartz scan jobs, SQS intake consumer, data-bridge `api/query` scanning, Mongo import orchestration) was retired under LKPR-204. The Mongo-backed public endpoints (`/api/sites`, `/api/parties`, `/api/countries`, `/api/sitetypes`, `/api/species`, `/api/reference/*`) remain in the codebase but return `404` unless `LegacyEndpointsEnabled` is set to `true`.

### High-level Architecture

#### System Context Diagram

![KRDS System Context Diagram](../diagrams/krds-system-context-diagram.png)

#### Container Diagram

![KRDS Container Diagram](../diagrams/krds-container-diagram.png)

### Dependencies

**Primary Dependencies:**
- **MongoDB**: Database storing livestock data:
  - **Party Data**: Livestock keepers (parties)
  - **Site Data**: Holdings and premises (sites)
  - **Reference Data**: Species, countries, roles, premises types, production usage, site identifier types
  - **Relationship Data**: Party-site relationships, group marks, communications
  - **User Accounts**: User account records
- **Data Bridge API**: External service publishing the SQLite read-model artifacts consumed by the cache services

**Infrastructure Dependencies:**
- **Container Runtime**: Docker for containerized deployment

## Ownership & Contacts

**Primary Team:** TBD

**On-call Escalation:** TBD

**Communication Channels:**
- Slack Alerts:
  - #cas-team-alerts-non-prod (Defra Digital team Slack)
  - #cas-team-alerts-prod (Defra Digital team Slack))
- Teams:
  - MST-Defra-LITP Digital Delivery (Defra Teams)
- Jira:
  - https://eaflood.atlassian.net/jira/software/c/projects/ULITP/boards/6643
- Confluence:
  - https://eaflood.atlassian.net/wiki/spaces/LDD/pages/5785682190/Keeper+Reference+Data+Service+KRDS

## Operational Characteristics

**Expected Throughput:**
- API: TBD
- SQLite cache refresh: configured via `ReadModelSqliteCache` `RefreshIntervalHours`

**Latency SLOs:**
- API Queries: TBD
- Health Checks: TBD

**Rate Limits:**
- API pagination: Default 10, max 500, Sites max 100

**Scheduled Operations:**
- None — the Quartz scan jobs were retired with the ETL pipeline (LKPR-204). The SQLite caches refresh in-process on a timer.

**Deployment:**
All deployment operations driven through the CDP portal: https://portal.cdp-int.defra.cloud/services/ls-keeper-data-api

## Monitoring & Observability

### Dashboards
Each environment has 2 corresponding Grafana dashboards:

**Service Dashboard** - Common performance metrics:
- CPU, memory and network usage
- Request rates and response times
- Error rates and status codes

**Custom Dashboard** - API-specific metrics:
- Overall health status
- Integration connectivity (MongoDB, Data Bridge API)
- Logged errors and warnings

All dashboards are linked in the CDP portal.

### Key Metrics

**HTTP Request Metrics (via ApplicationMetrics):**
- `requests_total`: Total number of requests by operation and status
- `duration_milliseconds`: Duration of operations in milliseconds
- `http_requests`: Request count with method, endpoint, status_code, status tags (via ExceptionHandlingMiddleware)
- `http_errors`: Error count with error_type, exception_type, status_code tags

**Health Check Metrics:**
- `keeperdata.health.status`: Current health status (2=Healthy, 1=Degraded, 0=Unhealthy)

### Log Locations

**Local Development:**
- Container logs via `docker compose logs keeperdata_api`
- Structured JSON logging with ECS format

**Deployed environments:**
- Logs stored in CloudWatch and accessed via OpenSearch
- Environment-specific log access links available in CDP portal

### Health Check Endpoints

- **Primary**: `GET /health` - Returns comprehensive system health
- **Basic**: `GET /` - Simple aliveness check (returns "Alive!")

### Alerts Configuration

**Standard CDP Alerts:**
- Standard set of CDP platform alerts configured for all environments

**Service-specific Alerts:**
- `ls-keeper-data-api-health-status`: Triggered if the healthcheck reports unhealthy

## Common Failure Modes & Incident Procedures

**TBD** - No specific failure modes or incidents have been identified yet. This section will be updated as operational experience is gained and patterns emerge.

## Local Tools

**Note:** For detailed local development procedures and setup instructions, see [README.md](README.md)

### Local Development
```bash
# Start full environment
docker-compose -f docker-compose.yml -f docker-compose.override.yml up --build -d

# View logs
docker compose logs -f keeperdata_api

# Stop environment
docker-compose down -v

# Run tests
## Excluding integration tests
dotnet test KeeperData.Api.sln --collect:"XPlat Code Coverage" --filter Dependence!=testcontainers

## Integration tests
dotnet test KeeperData.Api.sln --collect:"XPlat Code Coverage" --filter Dependence=testcontainers

# Format code
dotnet format ./KeeperData.Api.sln --verbosity diagnostic
```

### Health Checks
```bash
# Basic health check
curl http://localhost:5555/health

# Pretty-printed health status
curl http://localhost:5555/health | jq '.'

# Simple aliveness
curl http://localhost:5555/
```

### Service Restart
```bash
# Docker Compose restart
docker compose restart keeperdata_api

# Full environment restart
docker compose down && docker compose up -d
```

### Database Operations
```bash
# Connect to MongoDB (local)
mongosh mongodb://localhost:27019

# Check database status
mongosh --eval "db.adminCommand('ping')"
```

## CDP Tools

### Health Checks
```bash
# Basic health check
curl http://localhost:8085/health

# Pretty-printed health status
curl http://localhost:8085/health | jq '.'

# Simple aliveness
curl http://localhost:8085/
```

### Database Operations

**Note:** Mongo procedures TBD

## Release & Rollback Procedures

### Deployment Process
All deployments handled through the CDP Portal

### Rollback Process
Rollbacks are handled be redeploying the previous version through the CDP Portal

### Validation Steps
- Health check returns "Healthy"
- API endpoints respond correctly
- SQLite caches load the latest artifacts
- External integrations working
- No error spike in logs

## Configuration & Secrets

### Configuration Sources
- **Primary**: Environment variables
- **Local**: `docker-compose.override.yml`
- **Deployed**: Environment variables defined in `cdp-app-config` repo

### Key Configuration
```json
{
  "Mongo": {
    "DatabaseUri": "Connection string",
    "DatabaseName": "ls-keeper-data-api"
  },
  "ReadModelSqliteCache": {
    "Enabled": true,
    "CachePath": "data/cache",
    "FilePattern": "krds-db_",
    "LatestArtifactRoute": "api/etl/staging/sqlite/latest",
    "RefreshIntervalHours": 24
  },
  "ApiClients": {
    "DataBridgeApi": {
      "BaseUrl": "External API base URL",
      "BridgeApiSubscriptionKey": "API key"
    }
  },
  "AdminEndpointsEnabled": false,
  "LegacyEndpointsEnabled": false
}
```

### Secret Rotation
1. Update secrets in secret management system
2. Update environment configuration
3. Restart service to pick up changes
4. Verify connectivity to all dependent services

## Security & Compliance

### Authentication/Authorization
- **Internal Service**: Basic and Bearer token handlers. Bearer tokens issued by AWS Cognito
- **Health Endpoints**: Anonymous access allowed
- **AWS Services**: Cognito based identity management, owned by CDP team

### API Gateway Client Credentials
 - **Recycling client secrets**: The team can request for the client secret to be recycled by the CDP team. The CDP team can rotate the credentials by creating a new one and then expiring the old one after confirmationo that the new one is in use. CDP do not enforce any fixed rotation period.
 - **Federated identity**: CDP do not support federated authorization/authentication with the API Gateway currently. The way identity providers work with API Gateway make client id the standard (for now at least).

### Data Classification
- **PII**: Contains personal information of livestock keepers
- **Business Critical**: Essential for livestock traceability
- **Retention**: Follow DEFRA data retention policies

### Audit Logging
- All API requests logged with correlation IDs
- Health check executions recorded
- Configuration changes audited

### Compliance Notes
- GDPR compliance for personal data
- DEFRA data handling requirements
- AWS security best practices

## Appendices

### API Specifications
- **OpenAPI/Swagger**: Swagger UI is available at `/swagger`; the generated v2 OpenAPI 3.1 contract is available at `/openapi/v2.json` and as `keeper-data-api-openapi_v2.json` on each GitHub Release from `main`.
- **Endpoints**:
  - `GET /api/v2/cph-associations` - Retrieve CPH associations by email
  - `GET /api/v2/holdings/{county}/{parish}/{holding}` - Retrieve holding details by CPH
  - `POST /api/v2/user-accounts` - Ensure a user account exists
  - `GET /api/v2/user-accounts/{subject}` - Retrieve a user account by subject
  - `POST /api/v2/delegations` - Invite a person to be a delegate or keeper administrator on holdings the inviter administers
  - `POST /api/v2/delegations/eligibility` - Check a person can be appointed, recording any refusal
  - `PUT /api/v2/delegations/{delegationId}/role` - Promote a delegate to keeper administrator on some of their holdings, or change them back on one
  - `POST /api/admin/sqlite-cache/refresh` - Force a cache refresh (requires `AdminEndpointsEnabled`)
- **Legacy endpoints** (`/api/sites`, `/api/parties`, `/api/countries`, `/api/sitetypes`, `/api/species`, `/api/reference/*`): disabled by default; return `404` unless `LegacyEndpointsEnabled` is set to `true`. They only ever serve stale data now that ingest has moved to the data-bridge ETL.

### Known Quirks & Tribal Knowledge

**SQLite caches:**
- The read model cache service is a hosted service; on start-up it downloads the latest artifact from the data bridge and refreshes on `RefreshIntervalHours`
- The `api/v2/holdings`, `api/v2/cph-associations` and `api/v2/user-accounts` endpoints return `503` until the read model cache has loaded
- The admin refresh endpoint (`api/admin/sqlite-cache/refresh`) can force a reload and is gated by `AdminEndpointsEnabled`

**MongoDB:**
- Connection pooling managed automatically
- Health check uses simple ping command
- MongoDB transactions are not used

**Development Environment:**
- `ApiClients:DataBridgeApi:UseFakeClient` serves a fake artifact source for local development without the bridge
- Different Docker Compose overrides for Mac ARM vs Intel

### Useful Queries & Commands

**MongoDB Queries:**
```javascript
// Check collections
show collections

// Count documents in collections
db.parties.countDocuments()
db.sites.countDocuments()

// Recent updates
db.parties.find().sort({lastUpdatedDate: -1}).limit(10)
```

**Log Analysis:**
```bash
# Find correlation ID traces
grep "correlationId.*abc-123" <log-file>

# Watch cache refresh activity
grep "SqliteCache" <log-file> | tail -f

# Check health check patterns
grep "health.*check" <log-file>
```

---
*Last Updated: January 2026*
*Version: 1.0*

## Recipient invitation viewing (LKPR-423)

`GET /api/v2/delegations/{invitationId}` is a read-only recipient endpoint.
It requires the existing BasicOrBearer service credentials **and** a signed
Defra ID ID token in `X-Defra-Id-Token`. The API independently verifies RS256
signature, discovery issuer, approved client audience and expiry. Recipient
email comes from the verified `email` claim (or B2C `emails` claim); an account
ID or email query parameter cannot select another recipient.

Configure these environment variables on ls-keeper-data-api:

- `InvitationIdentity__DiscoveryUrl`: the same approved discovery URL as the UI.
- `InvitationIdentity__ClientId`: the same approved client ID as the UI.

There is no additional secret. With neither setting, this endpoint returns 503
and existing endpoints remain unchanged. A partial/invalid configuration fails
startup. HTTPS metadata is required outside ASP.NET Development; only loopback
or single-label container HTTP discovery hosts (e.g. `cdp-defra-id-stub`) are
allowed in Development. API outbound proxy access must allow
discovery and JWKS. Do not log the identity header, tokens or recipient emails.

The response has `invitation` (DelegationDto), `businessName` (nullable) and
`holdings` (`cphNumber`, nullable `name`). Names come from the SAM read model;
the CPH numbers and offered role come from the stored invitation. Missing names
do not remove holdings. Missing and wrong-recipient invitations return the same
404. Invalid/expired identity returns 401; the UI obtains a fresh login. The
response is not cacheable. Expired invitations are reported as expired without
writing status or audit entries during GET. This operation never grants access.

Acceptance, decline and email delivery remain separate stories. In particular,
do not treat possession of an invitation ID as acceptance or proof of identity.

Run the normal unit/component suite:
`dotnet test KeeperData.Api.sln --filter "Dependence!=testcontainers"`.
New tests validate real signed identity tokens, service authentication,
recipient isolation, read-only expiry, unavailable invitations and missing names.


### Invitation acceptance (LKPR-425)

POST /api/v2/delegations/{invitationId}/accept requires service credentials and the recipient signed ID token. Subject and email come only from token verification. The account must exist with matching subject/email; the inviter must still administer all offered CPHs, as a CPH holder in their current association snapshot or as an active keeper administrator (see LKPR-392 below). Acceptance binds an active relationship, in the offered role (delegate or keeper administrator), to that account and records the audit event in one conditional MongoDB write. No CPH-holder associations are modified. GET /api/v2/delegations/mine exposes only active relationships bound to the verified subject account. Existing holding/service endpoints must use this delegated permission model before granting access; the UI currently exposes a delegated-holdings overview, not livestock record operations.

Retries of an already accepted invitation by the same account succeed without another audit entry. Wrong recipients return 404; expired/withdrawn/concurrently changed invitations return 409. Re-invitation expiry also uses a conditional write, so it cannot overwrite a concurrent acceptance. Administrator status is visible via the existing business delegation list; email notifications remain separate Notify work.


### Decline invitation (LKPR-426)

POST /api/v2/delegations/{invitationId}/decline uses the same independently verified recipient identity. It atomically records declined status and an invitation-declined audit event and unsets liveKey, permitting a new invitation. No active relationship or CPH-holder association is created. Repeated declines by the bound recipient are idempotent; active/expired/withdrawn invitations cannot be declined. The existing business delegation list exposes the declined outcome to the inviter.

### Appoint keeper administrators (LKPR-392)

An account administers a holding when it is the CPH holder, or an active keeper administrator for that holding. Only an administrator can invite people to a holding or list a business's people and delegations. Delegates administer nothing.

POST /api/v2/delegations takes an optional `role`: `delegate` (the default) or `keeper-administrator`. It returns 403 when the inviter does not administer every offered holding, 400 when they invite themselves, and 409 when the person already has access or an invitation waiting.

POST /api/v2/delegations/eligibility makes the self and existing-access checks before holdings are chosen. It returns 200 with `eligible` and, when refused, a `reason` of `self` or `existing`. It returns 403 when the appointer administers nothing in the business.

Both endpoints store each self or existing-access refusal in the `appointmentRejections` MongoDB collection, with the appointer, recipient, business, role, holdings (where chosen), date, reason and outcome. The 403 responses are not recorded there. Completed appointments are recorded in each delegation's audit trail. The collection holds names and email addresses, so do not copy its contents into logs or tickets.

### Change a person's role (LKPR-433, LKPR-438)

PUT /api/v2/delegations/{delegationId}/role takes `actorAccountId`, `cphNumbers` and `role`: `keeper-administrator` to promote a delegate, or `delegate` to change a keeper administrator back, which takes one holding at a time. The actor must administer every holding listed. It returns 403 when they do not, 400 when it is their own delegation, 404 when there is no such delegation, and 409 when the delegation is not active, does not cover every holding listed, or changed while it was being updated. Holdings where the person already has the role are left as they are, so a retry succeeds without another audit entry.

A delegation has one `role`, and `keeperAdministratorCphNumbers` lists the holdings a delegate is a keeper administrator on when that is only some of them. Once they administer every holding, `role` becomes `keeper-administrator` and the list is removed. Changing one back makes `role` `delegate` again, with the rest in the list. API responses always give `keeperAdministratorCphNumbers` in full, whichever way it is stored. Existing delegations need no migration.

The roles and a `promoted-to-keeper-administrator` or `demoted-to-delegate` audit entry, with the actor, recipient, holdings and time, are stored in one conditional MongoDB write. Refusals are not recorded. No notification is sent.


### Withdraw pending invitations (LKPR-428)

- `GET /api/v2/delegations/{invitationId}/manage?businessId=...` returns the invitation,
  business and holding details for the authenticated managing account. It never changes state.
- `POST /api/v2/delegations/{invitationId}/withdraw` accepts `{ "businessId": "..." }`.
  Both operations require existing service authentication and a signed `X-Defra-Id-Token`.
  The actor is resolved from the verified token subject; body/query account IDs and subjects
  cannot override that identity. Reuses `InvitationIdentity` discovery/JWKS configuration.
- The account must be undeleted and administer every offered holding in the specified
  business, as a CPH holder, an active keeper administrator, or both. Authority uses the
  shared AppointmentService and includes per-holding promotions. Revocation/demotion
  takes effect on the next request; inactive or wrong-business roles grant no authority.
- A pending, unexpired invitation is conditionally changed to `withdrawn`, with `liveKey`
  removed and one `invitation-withdrawn` event appended in the same MongoDB write. Original
  creation history is retained. Audit includes actor ID/name, time, recipient, business,
  role and holdings. Retrying a completed withdrawal succeeds without another event.
- Acceptance, decline, expiry and withdrawal compete on the pending status. The losing
  action returns 409. Active, declined and expired invitations cannot be withdrawn.
- Withdrawn invitations are absent from `/delegations/people` and active `/delegations/mine`.
  The existing recipient GET still returns `withdrawn` to the verified recipient so an old
  link can explain why it is invalid; acceptance and decline return 409. A fresh invitation
  for the same business/email can be created without deleting the withdrawn record.
- Management responses are not cacheable. Missing/invalid tokens return 401; unavailable
  identity configuration returns 503; missing or mismatched invitations return 404;
  insufficient holding authority returns 403; malformed identifiers/business return 422.

- Recipient inbox scope: LKPR-425's potential journey mentions pending invitations
  after sign-in or an inbox, but its refinement comments leave this to the prototype.
  LKPR-437 specifies active approved relationships only. LKPR-428 does not add an inbox;
  any future pending list must omit withdrawn invitations. The direct recipient link
  and both response actions already enforce the withdrawn state.
