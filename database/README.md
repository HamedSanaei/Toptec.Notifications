# SQL Server schema migrations

The scripts in migrations/ are the source of truth for the Notifications schema.
They are versioned independently of the NuGet package and are never executed by
the runtime. The current schema version is 1.

## Deployment

- Back up the target database and verify the database name and environment.
- Use an approved SQL Server account with DDL permissions; the runtime account
  does not need schema creation rights.
- Run the versioned SQL script externally, outside an existing transaction with IMPLICIT_TRANSACTIONS OFF.
  For example, using Windows integrated authentication:

~~~powershell
sqlcmd -S "<server>" -d "<consumer-database>" -E -b -i database/migrations/V001__InitialOutbox.sql
~~~

- Verify that notifications.SchemaVersions contains component
  Toptec.Notifications with Version = 1. Start the new worker only after
  successful deployment. The runtime probes the two required tables and the
  logical version; it does not run DDL.

## Existing installations

V001 accepts the original EF-created version-1 schema when its required
columns, indexes, key collation and enabled, trusted check constraints and unique index options match
the expected contract. It preserves rows, IDs, version timestamps and existing
legacy migration history. Fresh installs do not create an EF history table.
The archived old SQL is only a regression-test fixture, not a deployment script.

The script uses a transaction-owned application lock to serialize concurrent
deployments. An incomplete schema, missing or incompatible version marker, or
detected structural drift is rejected; it does not attempt destructive repair
or downgrade. Investigate discrepancies before retrying. Backups and review
remain necessary, particularly if schema definitions have been manually altered.

## Future migrations

Do not rewrite deployed migration semantics. Add a new ordered Vnnn script
with explicit expected-version and repeat-execution behavior, transactional
DDL/data migration and an updated logical version marker on successful commit.
Update the runtime's expected version, compatibility tests and deployment
instructions together. The V001 script currently accepts only version 1;
before introducing a higher version, define the ordered upgrade/rerun strategy
for already-upgraded databases. CI distributes the exact tested SQL files.

Rollback requires a separately reviewed plan and a backup; no destructive
automatic down migration is provided.

Use a dedicated deployment connection. The script rejects an active transaction
or implicit-transaction mode without rolling back caller work. The idempotency
index must not use IGNORE_DUP_KEY. Custom triggers and unreviewed schema changes
are not supported. The lightweight runtime probe is not a full schema audit.
