# SinkingFunds Architecture Reference

Analyzed: November 1, 2026

## Purpose and scope

This document describes the existing SinkingFunds .NET solution as a reference for building a separate nutrition tracking application in a similar architectural style. It records implementation details, limitations, and recommendations rather than proposing changes to SinkingFunds.

The analysis examined actual `.cs`, `.csproj`, Razor, configuration, and SQL migration files across all five projects. It includes the current working-tree Identity configuration, which was uncommitted at analysis time. No application execution, builds, dependency installation, database inspection, or test execution was performed. Existing tests create and delete database files, so their behavior was assessed from source only.

Statements describe observed source unless labeled **Interpretation**, **Expected consequence**, or **Recommendation**. Runtime behavior and the schema of any existing local database have not been verified.

## Architectural overview

SinkingFunds is a domain-centered layered application. Domain objects enforce financial rules; an application service coordinates use cases; a repository interface separates application logic from persistence; a SQLite adapter stores and reconstructs domain objects. The ASP.NET Core Web project hosts both Razor Pages and an HTTP API and acts as the composition root.

**Interpretation:** This implements the central dependency principles of Clean Architecture and ports and adapters without a mediator, command bus, or extensive framework abstraction. `IEnvelopeRepository` is a persistence port and `SqliteEnvelopeRepository` is an adapter. `Envelope` behaves as an aggregate root.

All projects target `net10.0` and enable nullable reference types and implicit usings.

## Directory and project tree

Generated output, IDE metadata, and individual project files are omitted from this tree. Every project has its own `.csproj`.

```text
SinkingFundsApp/
├── SinkingFunds.sln
├── ARCHITECTURE_REFERENCE.md
├── SinkingFunds.Domain/
│   ├── Entities/
│   │   ├── Envelope.cs
│   │   ├── Transaction.cs
│   │   └── RecurringRule.cs
│   ├── Enums/
│   │   ├── TransactionType.cs
│   │   └── FrequencyUnits.cs
│   └── Exceptions/
│       └── DomainValidationException.cs
├── SinkingFunds.Application/
│   ├── Abstractions/IEnvelopeRepository.cs
│   └── Services/EnvelopeService.cs
├── SinkingFunds.Infrastructure/
│   ├── Adapters/
│   │   ├── SqliteEnvelopeRepository.cs
│   │   └── InMemoryDb.cs
│   ├── Persistence/SqliteSchemaInitializer.cs
│   └── Migrations/
│       ├── 001_AddTargetAmount.sql
│       └── 002-AddRuleAmount.sql
├── SinkingFunds.Web/
│   ├── Program.cs
│   ├── Controllers/EnvelopesController.cs
│   ├── Data/AccountDbContext.cs
│   ├── Dtos/
│   │   ├── CreateRequest.cs
│   │   ├── DepositRequest.cs
│   │   ├── WithdrawRequest.cs
│   │   ├── UpdateTargetAmountRequest.cs
│   │   └── UpdateMonthlyContributionRequest.cs
│   ├── Middleware/ApiExceptionMiddleware.cs
│   ├── Pages/
│   │   ├── EnvelopeUI.cshtml
│   │   ├── EnvelopeUI.cshtml.cs
│   │   └── _ViewImports.cshtml
│   ├── wwwroot/css/envelope-ui.css
│   ├── Properties/launchSettings.json
│   ├── appsettings.json
│   ├── appsettings.Development.json
│   └── SinkingFunds.Web.http
└── SinkingFunds.Tests/
    ├── Domain/
    │   ├── EnvelopeTests.cs
    │   └── EnvelopeErrorHandlingTests.cs
    ├── Application/
    │   ├── EnvelopeServiceTestsInMemory.cs
    │   └── EnvelopeServiceTestSqlite.cs
    ├── Infrastructure/
    │   ├── InMemoryAdapterTests.cs
    │   └── SqliteEnvelopeRepositoryTests.cs
    ├── Integration/EnvelopeServiceSqliteTests.cs
    └── UnitTest1.cs
```

## Project dependencies

Arrows below mean a direct project reference, not runtime call direction.

```mermaid
flowchart TD
    Web[SinkingFunds.Web] --> Application[SinkingFunds.Application]
    Web --> Infrastructure[SinkingFunds.Infrastructure]
    Infrastructure --> Application
    Infrastructure --> Domain[SinkingFunds.Domain]
    Application --> Domain
    Tests[SinkingFunds.Tests] --> Domain
    Tests --> Application
    Tests --> Infrastructure
```

| Project | Responsibility | Direct project references |
|---|---|---|
| Domain | Entities, invariants, domain exception, enums | None |
| Application | Use cases, repository contract, summary projection | Domain |
| Infrastructure | SQLite persistence, reconstruction, schema initialization | Application, Domain |
| Web | Razor UI, HTTP API, composition, Identity configuration | Application, Infrastructure |
| Tests | Domain, service, adapter, and integration verification | Domain, Application, Infrastructure |

Domain and Application have no external package references. Infrastructure uses `Microsoft.Data.Sqlite` 10.0.3. Web references ASP.NET Core Identity EF Core/UI 10.0.13, EF Core SQLite 10.0.13, and ASP.NET Core OpenAPI 10.0.0. Envelope persistence uses raw SQLite commands; Identity uses EF Core.

## Domain layer

### Envelope

Source: [Envelope.cs](SinkingFunds.Domain/Entities/Envelope.cs).

An envelope owns an ID, name, active flag, optional target, transaction collection, and optional recurring rule. New envelopes generate a GUID and start active. A second constructor restores persisted identity and state.

Business behavior:

- Names must contain non-whitespace text and are trimmed.
- Deposits create and append validated deposit transactions.
- Withdrawals create a validated withdrawal transaction, reject an amount exceeding the current balance, and append only after that check succeeds.
- Targets must be greater than zero and at most $1,000.
- A recurring rule cannot be null when assigned.
- Balance is computed from transaction history: deposits increase it and withdrawals decrease it.

There is no persisted balance column or cached running total. Private property setters direct ordinary mutations through domain methods.

Encapsulation and invariant limits:

- Public `AddExistingTransaction` supports reconstruction but permits callers to bypass withdrawal balance checks.
- `GetTransactions` exposes the actual `Collection<Transaction>` as `IEnumerable<Transaction>`; callers can cast it back and mutate it.
- Restored IDs are not checked for empty GUIDs.
- `IsActive` has no transition methods and does not guard deposits or withdrawals.
- There are no operations to clear a target or recurring rule.
- Name uniqueness is not enforced.
- The $1,000 ceiling does not apply to individual deposit or withdrawal amounts.

### Transaction

Source: [Transaction.cs](SinkingFunds.Domain/Entities/Transaction.cs).

A transaction has an ID, description, positive decimal amount, direction, and occurrence timestamp. One constructor generates an ID; another restores it. Descriptions are required and trimmed. Amounts must exceed zero. Direction values, IDs, and dates are not explicitly validated.

`TransactionType` contains `Deposit` and `Withdrawal`. Balance calculation treats any non-deposit direction as subtraction.

### RecurringRule

Source: [RecurringRule.cs](SinkingFunds.Domain/Entities/RecurringRule.cs).

A rule stores frequency, unit, contribution amount, active flag, and next due date. Frequency must exceed zero; amount must be greater than zero and at most $1,000. New rules start active. `FrequencyUnits` supports days, weeks, and months, but enum values and due dates are not explicitly validated.

The examined source contains no scheduler, due-date advancement, or automatic recurring-deposit execution. The rule currently supports configuration and forecasting.

### Exceptions

`DomainValidationException` represents the withdrawal-over-balance failure. Other guards use standard `ArgumentException`, `ArgumentOutOfRangeException`, and `ArgumentNullException`. This is a mixed exception vocabulary rather than a uniform domain error model.

## Application layer

Sources: [EnvelopeService.cs](SinkingFunds.Application/Services/EnvelopeService.cs), [IEnvelopeRepository.cs](SinkingFunds.Application/Abstractions/IEnvelopeRepository.cs).

`EnvelopeService` receives `IEnvelopeRepository` through constructor injection. It orchestrates creation, deletion, deposits, withdrawals, balance reads, target updates, monthly contribution configuration, and summary listing.

The standard mutation sequence is:

```text
repository.GetById → domain operation → repository.Save
```

The service delegates financial validation to entities. It has no SQL or HTTP dependency. Creation constructs an envelope and calls `Add`; deletion delegates directly to `Delete`.

The repository contract contains synchronous `Add`, `GetById`, `Save`, `GetAll`, and `Delete`. It has no cancellation, asynchronous contract, explicit transaction boundary, user scope, or concurrency token. `GetById` returns a non-null envelope; implementations throw when missing.

### Summary projection and funding estimates

The service declares a nested mutable `EnvelopeSummary` with ID, name, balance, target, contribution amount, and `MonthsRemaining` text. It returns summaries instead of full entities from the listing use case.

When both a target and rule exist, the estimate is:

```text
remaining = target − balance
months = ceiling(remaining / contribution)
```

The display result is `Funded` when remaining is non-positive, a month count up to twelve, or `> 1 year`. Otherwise it is `Not set`.

Consequences:

- A funded envelope without a recurring rule still receives `Not set`.
- Frequency and unit are ignored, although the domain can represent non-monthly rules.
- Presentation strings are generated in Application.
- Balance is recalculated multiple times during projection.

`SetMonthlyContribution` always creates a frequency-one monthly rule due at `DateTime.Today.AddMonths(1)`. The clock is an implicit dependency, and local date is used here while controllers timestamp transactions with UTC.

## Infrastructure and persistence

### Database configuration and representation

The configured envelope connection is `Data Source=sinkingfunds.db`. This is a relative database path; its resolved location depends on process execution context.

| Table | Columns expected by repository |
|---|---|
| Envelopes | Id TEXT primary key, Name TEXT, IsActive INTEGER, TargetAmount REAL nullable, RuleAmount REAL nullable |
| Transactions | Id TEXT primary key, Description TEXT, Amount REAL, Direction TEXT, OccurredOn TEXT, EnvelopeId TEXT |

GUIDs and enum names are serialized as text. Boolean state is stored as 0/1. Decimal amounts are stored in SQLite REAL columns and read through `double` before conversion to `decimal`. Dates use default `ToString()` and `DateTime.Parse()`.

**Expected consequence:** Floating-point conversion can lose monetary precision. Default date formatting is culture-dependent and does not explicitly preserve UTC kind or offset.

### SQLite repository

Source: [SqliteEnvelopeRepository.cs](SinkingFunds.Infrastructure/Adapters/SqliteEnvelopeRepository.cs).

The repository retains only a connection string and opens a connection per operation. SQL inputs use parameters. Connections, commands, and readers in the repository generally use `using` disposal.

`GetById` reads the envelope, restores its identity and target, reconstructs a monthly rule if `RuleAmount` is present, and loads all its transactions. Transaction IDs are preserved. Missing envelopes throw `KeyNotFoundException`.

Only the recurring amount is persisted. Frequency, unit, active status, and due date are discarded. Every load recreates the rule as monthly and sets its due date one month from the current local date. Thus reconstruction does not preserve the full domain state.

`GetAll` reads envelope IDs and calls `GetById` for each. For N envelopes it executes approximately 1 + 2N queries and opens 1 + N connections, loading all transaction histories to build summaries. There is no pagination or explicit ordering.

`Save` updates the envelope row, deletes all existing transaction rows for that envelope, and reinserts its full in-memory history. Even target-only or contribution-only updates rewrite transaction history.

`Add` inserts the envelope and then its transactions. `Delete` deletes transactions before deleting the envelope. Neither deletion nor save checks affected row counts to report a missing envelope.

### Atomicity and concurrency

No explicit database transaction wraps the multi-statement `Add`, `Save`, or `Delete` operations.

**Expected consequence:** A failure between statements can leave partial state. In `Save`, a failure after deleting transactions can remove or truncate stored history. Concurrent callers can load the same envelope and overwrite each other's changes because no version or concurrency check is performed. A valid in-memory withdrawal check does not coordinate simultaneous operations.

The schema declares no foreign key from transactions to envelopes, no index on `EnvelopeId`, and no check constraints for valid amounts or directions. Referential integrity and business validity depend on application behavior.

### Schema initialization and migrations

Sources: [SqliteSchemaInitializer.cs](SinkingFunds.Infrastructure/Persistence/SqliteSchemaInitializer.cs), [migration 001](SinkingFunds.Infrastructure/Migrations/001_AddTargetAmount.sql), [migration 002](SinkingFunds.Infrastructure/Migrations/002-AddRuleAmount.sql).

Startup calls `SchemaVerification`, which executes `CREATE TABLE IF NOT EXISTS` for envelopes and transactions. The initializer includes `TargetAmount` but omits `RuleAmount`, despite repository reads and writes expecting it.

Two standalone SQL scripts add `TargetAmount` and `RuleAmount`. No migration runner or migration-version table appears in the examined source.

**Expected consequence:** A fresh database initialized by startup is incompatible with current repository operations until `RuleAmount` is added externally. Whether an existing local database has already been migrated is unknown. Applying the target migration blindly to a fresh initialized database would encounter an existing column.

`SchemaVerification` does not dispose its connection. Its commands are also not explicitly disposed. An unused `EnsureRecurringRuleTable` method throws `NotImplementedException`.

### In-memory adapter

[InMemoryDb.cs](SinkingFunds.Infrastructure/Adapters/InMemoryDb.cs) stores envelope object references in a list. `Add` and `GetById` are implemented; `Save`, `GetAll`, and `Delete` throw `NotImplementedException`. It does not implement the complete behavior required by the application and is not interchangeable with SQLite for all use cases.

## Web layer

### Composition and request pipeline

Source: [Program.cs](SinkingFunds.Web/Program.cs).

| Registration or setup | Behavior |
|---|---|
| IEnvelopeRepository | Singleton SqliteEnvelopeRepository |
| EnvelopeService | Scoped |
| AccountDbContext | Registered through AddDbContext with SQLite |
| Identity | Default IdentityUser and EF Core stores |
| Controllers and Razor Pages | Both registered and mapped |
| OpenAPI | Registered; mapped in development |
| Envelope schema | Initialized directly before request handling |

The singleton repository is compatible with its current connection-string-only state. This lifetime does not provide operation atomicity or concurrency protection.

The explicit pipeline adds API exception middleware, HTTPS redirection, authorization, controller and Razor endpoints, and static files. No custom production exception page or custom unexpected-error handler is configured here.

### API endpoints

Source: [EnvelopesController.cs](SinkingFunds.Web/Controllers/EnvelopesController.cs).

| Method | Route | Successful result |
|---|---|---|
| GET | /api/envelopes | 200 with summaries |
| GET | /api/envelopes/{id}/balance | 200 with decimal balance |
| POST | /api/envelopes | 200 with created GUID |
| POST | /api/envelopes/{id}/deposit | 204 |
| POST | /api/envelopes/{id}/withdraw | 204 |
| PUT | /api/envelopes/{id}/target | 204 |
| PUT | /api/envelopes/{id}/monthly-contribution | 204 |
| DELETE | /api/envelopes/{id} | 204 |

Controllers delegate to `EnvelopeService`; they do not contain SQL or financial calculations. Deposit and withdrawal occurrence times are supplied by the server using `DateTime.UtcNow`. Request DTOs do not allow a client-selected transaction date. Creation uses 200 rather than a 201 response with a resource location.

### Razor Pages

Sources: [EnvelopeUI.cshtml](SinkingFunds.Web/Pages/EnvelopeUI.cshtml), [EnvelopeUI.cshtml.cs](SinkingFunds.Web/Pages/EnvelopeUI.cshtml.cs).

The `/EnvelopeUI` page renders management forms, envelope cards, and validation feedback. Its summary section currently contains labels without calculated totals. No root index page is present in the examined source.

The PageModel calls the API through HTTP instead of injecting the application service. Each handler creates an `HttpClient` and repeats `https://localhost:7005/`. GET loads JSON summaries into a separate nested `EnvelopeGridRow` type. POST handlers serialize anonymous objects matching API DTO shapes.

```mermaid
flowchart LR
    Browser[Browser form] --> Page[Razor PageModel]
    Page -->|HTTP JSON| API[EnvelopesController]
    API --> Service[EnvelopeService]
    Service --> Entity[Envelope behavior]
    Service --> Port[IEnvelopeRepository]
    Port --> Adapter[SqliteEnvelopeRepository]
    Adapter --> DB[(SQLite)]
```

**Interpretation:** The UI acts as a server-side API client within the same deployment. This exercises the API boundary but adds a network round trip and deployment dependency.

The hard-coded address matches the HTTPS launch profile. The HTTP-only profile uses port 5243. There is no centralized API client, configurable base address, or `IHttpClientFactory` registration. Clients and responses are inconsistently disposed. Network exceptions and errors during list reload are not handled by the PageModel.

Most successful mutations redirect to the page. Creation returns `Page()` after reloading data, which allows browser refresh to resubmit creation. API 400 responses are converted into ModelState errors and displayed through the Razor validation summary. Repeated response handling occupies much of the PageModel.

### Identity and ownership

Source: [AccountDbContext.cs](SinkingFunds.Web/Data/AccountDbContext.cs).

Identity uses EF Core with a separate `sinkingfunds-identity.db` SQLite database. `AccountDbContext` lives in Web and inherits `IdentityDbContext<IdentityUser>`. Configuration requires unique email and does not require confirmed accounts.

Observed boundaries and gaps:

- Envelope entities and tables have no owner/user ID.
- Repository operations do not scope data to a user.
- Neither the controller nor PageModel has an authorization requirement.
- No fallback authorization policy is configured.
- No Identity migrations or explicit Identity schema initialization appear in source.
- `UseAuthorization` is explicit; `UseAuthentication` is not. The latter's absence alone does not establish runtime behavior because hosting can automatically add middleware.
- PageModel API calls do not explicitly forward browser credentials.

**Interpretation:** Identity integration appears incomplete. Regardless of automatic middleware behavior, the envelope feature does not implement per-user data isolation.

## Validation and error handling

Source: [ApiExceptionMiddleware.cs](SinkingFunds.Web/Middleware/ApiExceptionMiddleware.cs).

For `/api` requests with responses not yet started, the middleware translates `DomainValidationException` and `ArgumentException` subclasses into HTTP 400 `ValidationProblemDetails` with `application/problem+json`. Domain messages use an empty field key and are displayed as general validation errors.

```text
Domain guard → exception → API middleware → validation JSON
             → PageModel ModelState → Razor validation summary
```

`[ApiController]` provides framework binding and model validation. Request DTOs have no explicit validation attributes; domain guards enforce whitespace and positive-amount rules. Non-nullable string properties can participate in MVC's implicit required validation, subject to framework behavior and configuration.

Gaps and inconsistencies:

- Missing-record `KeyNotFoundException` is not translated to 404.
- Deleting a missing ID normally still returns 204 because affected rows are not checked, although the UI contains special 404 handling.
- Unexpected exceptions and SQLite failures have no custom translation or logging in this middleware.
- Catching all argument exceptions can turn programming mistakes into apparent user errors.
- The PageModel binds shared Name, Description, and Amount fields across different forms.
- Withdrawal removes unrelated Name validation and checks ModelState. Target update removes unrelated entries but does not check validity. Other handlers also lack consistent ModelState checks.
- Invalid numeric binding may therefore be followed by an API call using a default value and produce a less precise domain error.
- Non-success API statuses generally become generic UI messages; network exceptions bypass that handling.

## End-to-end example: withdrawing money

Assumptions for this walkthrough: the envelope exists, its balance is $100, the API is reachable at the hard-coded HTTPS address, and the database has the columns expected by the repository. This is a source trace, not a recorded execution.

1. The user submits the envelope's withdrawal form with amount $20 and a description.
2. Razor routes the POST to `OnPostWithdraw`, binding the envelope ID, amount, and description.
3. The handler removes irrelevant Name validation and checks ModelState.
4. It sends JSON to `/api/envelopes/{id}/withdraw`.
5. The controller binds `WithdrawRequest` and calls `WithdrawFromEnvelope` with `DateTime.UtcNow`.
6. The service loads the envelope through `IEnvelopeRepository.GetById`.
7. SQLite reads the envelope and transactions and reconstructs the domain object.
8. `Envelope.Withdraw` validates the transaction and compares $20 with the $100 balance.
9. The domain appends the withdrawal; its computed balance becomes $80.
10. The service calls `Save`; SQLite updates the envelope and replaces its persisted transaction history.
11. The controller returns 204; the PageModel redirects to the page.
12. The GET handler requests summaries, the service calculates the new balance, and Razor renders $80.

```mermaid
sequenceDiagram
    participant B as Browser
    participant P as Razor PageModel
    participant C as API Controller
    participant S as EnvelopeService
    participant R as SQLite Repository
    participant E as Envelope
    participant D as SQLite
    B->>P: POST withdrawal form
    P->>C: POST withdrawal JSON
    C->>S: WithdrawFromEnvelope
    S->>R: GetById
    R->>D: Read envelope and transactions
    D-->>R: Persisted state
    R-->>S: Reconstructed envelope
    S->>E: Withdraw
    E-->>S: Validated mutation
    S->>R: Save
    R->>D: Update, delete history, reinsert history
    C-->>P: 204
    P-->>B: Redirect
    B->>P: GET page
    P->>C: GET summaries
    C->>S: GetAllEnvelopeSummaries
    S->>R: GetAll
    C-->>P: Summary JSON
    P-->>B: Render updated balance
```

For a $120 withdrawal, the domain throws before adding the transaction. Middleware returns 400, the PageModel adds the message to ModelState, and the page displays it. Missing records and database failures follow different, less complete error paths. Simultaneous withdrawals are not coordinated by this sequence.

## Testing architecture

The project contains 25 `[Fact]` methods, including one empty placeholder. Packages are xUnit 2.9.3, xunit.runner.visualstudio 3.1.4, Microsoft.NET.Test.Sdk 17.14.1, and coverlet.collector 6.0.4.

| Area | Existing tests |
|---|---|
| Domain | Initial balance, deposit, withdrawal, missing text, non-positive amounts, overdraw, invalid targets, null recurring rule |
| Application with fake | Deposit and withdrawal orchestration |
| Application with SQLite | Deposit and withdrawal round trips |
| Infrastructure | In-memory retrieval; SQLite envelope, transaction, and target inserts |
| Integration | Create, deposit, delete, then verify missing envelope |
| Web | No implemented tests found; Tests does not reference Web |

Tests generally use Arrange/Act/Assert and real SQLite for persistence checks. Tests classified under Application but backed by SQLite exercise multiple layers rather than isolated application units.

Static findings:

- The nested fake repository in `EnvelopeServiceTestsInMemory` throws from `Save`. Both tests invoke service methods that call it. **Expected consequence:** those tests fail before assertions.
- SQLite fixtures use the initializer that omits `RuleAmount`. **Expected consequence:** current repository operations fail against these fresh schemas.
- Several classes delete and reuse `test-sinkingfunds.db`. **Expected consequence:** parallel execution can cause file or state interference.
- Initializer connection disposal issues can also complicate database-file lifecycle.
- `UnitTest1.Test1` is empty.
- The in-memory adapter test adds the same object twice and checks reference identity, providing limited behavioral assurance.
- No `[Theory]` cases were found.

Missing coverage includes summary calculations, recurring-rule round trips, migration compatibility, full repository contract behavior, transaction rollback, concurrent writes, API error mappings, Razor handlers, and ownership/authorization.

No test pass/fail or coverage percentage is claimed because tests were not executed.

## Architectural assessment

### Strengths

- Domain behavior is independent of database and web frameworks.
- Business rules live in entities rather than controllers.
- Application orchestration is separated from persistence implementation.
- The repository contract points dependencies inward.
- Controllers are thin and request DTOs are separate from entities.
- Summary projection avoids exposing complete domain objects through the list API.
- Parameterized SQL is used for input values.
- Reconstruction preserves envelope and transaction identities.
- Standard validation problem responses connect domain errors to UI feedback.
- Tests cover core domain rules and include real persistence checks.

### Weaknesses and inconsistencies

| Significance | Finding | Effect |
|---|---|---|
| High | Schema initializer omits RuleAmount | Fresh databases cannot support repository operations |
| High | Multi-statement writes lack transactions | Partial failures can damage stored state |
| High | History replacement lacks concurrency checks | Concurrent changes can overwrite each other |
| High for multi-user use | No ownership or access requirements | Identity does not isolate envelope data |
| Medium | Incomplete adapters and fake Save | Repository substitutability and tests are incomplete |
| Medium | Hard-coded local HTTP calls | UI depends on development address and extra network handling |
| Medium | Partial recurring-rule persistence | Loaded state differs from originally configured state |
| Medium | Mutable collection exposure and public hydration | Callers can bypass aggregate rules |
| Medium | REAL money and default date serialization | Precision and temporal meaning are not robustly preserved |
| Medium | Full-history summary loading | Listing cost grows with transaction history |
| Medium | Inconsistent validation and missing 404 mapping | Users receive uneven errors |
| Lower | Presentation strings in Application | Formatting and calculation are coupled |
| Lower | Stale weatherforecast HTTP sample | The manual request sample does not describe the implemented API |

## Patterns for a separate nutrition application

### Reuse

1. Preserve Domain, Application, Infrastructure, Web, and Tests boundaries.
2. Keep domain rules framework-independent and enforce them through behavioral methods.
3. Use application services to coordinate use cases and delegate rules to the domain.
4. Define persistence interfaces in the application-facing boundary and implement them in Infrastructure.
5. Keep controllers focused on HTTP mapping.
6. Use explicit request contracts and read projections.
7. Translate expected domain failures consistently at the delivery boundary.
8. Combine fast domain tests with real-database integration tests.

### Improve before adopting

- Use versioned migrations and verify a fresh database supports the repository.
- Make multi-statement persistence atomic and define concurrency behavior.
- Implement the complete repository contract in test doubles and adapters.
- Choose either direct PageModel-to-application calls or a deliberate, configured API client. For a single Razor deployment, direct service calls avoid the internal HTTP dependency. A separately consumed API can justify a configured client and explicit credential handling.
- Add user ownership and authorization early if the nutrition application supports accounts.
- Separate calculated values/statuses from UI wording.
- Persist all domain state required for faithful reconstruction.
- Expose genuinely read-only collections and constrain hydration access.
- Define numeric precision, units, dates, time zones, and occurrence-date input explicitly.
- Inject a clock where current date affects behavior.
- Isolate test databases and cover migrations, errors, ownership, and persistence failure paths.

### Nutrition-specific design remains undecided

**Recommendation:** Determine aggregate boundaries from nutrition requirements rather than renaming financial entities. Daily logs, meals, food definitions, portion quantities, nutrient snapshots, and goals are possible concepts, not observed requirements or an approved design.

Questions to settle when designing that separate application include whether historical meals retain nutrient snapshots when food definitions change, how serving units convert, which local date owns a logged meal, whether users can backdate entries, and which records are private or shared. These decisions should drive domain invariants and persistence boundaries.

## Verification limits

This reference is a source snapshot, not a runtime certification. It does not establish the current local database schema, whether external migration steps have been performed, whether the application currently builds, whether Identity login works, or which tests pass. Architecture labels describe an interpretation of the implementation; runtime failure predictions are explicitly identified. No SinkingFunds source was changed as part of the analysis; this reference document was added afterward at the user's request.
