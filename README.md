# Tourist Itinerary Management System (Project-SPM)

[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![PostgreSQL](https://img.shields.io/badge/PostgreSQL-16-336791?logo=postgresql&logoColor=white)](https://www.postgresql.org/)
[![Docker](https://img.shields.io/badge/Docker-Enabled-2496ED?logo=docker&logoColor=white)](https://www.docker.com/)
[![Testing](https://img.shields.io/badge/Tests-xUnit%20%2B%20FluentAssertions-25c2a0)](https://xunit.net/)

An enterprise-grade tourist itinerary management system developed in **C# / .NET 8** following **Clean Architecture**, **Domain-Driven Design (DDD)**, and the **State Pattern**.

---

## 🏛️ Architecture & Design Patterns

The solution is organized according to Clean Architecture principles, ensuring strict separation of concerns and testability:

```
ProjectSPM.slnx
├── src/
│   ├── Domain/                 # Core entities, Value Objects, State Pattern (zero external dependencies)
│   │   ├── Common/             # Result pattern & value containers
│   │   ├── Entities/           # Itinerary aggregate root, ExperienceProposal, ExperiencePackage, ExperienceRating
│   │   └── States/             # IItineraryState, IParticipationState, IProposalState, IPackageVersionState
│   ├── Application/            # Application use cases, DTOs, service & repository interfaces
│   │   ├── DTOs/               # Request/Response DTOs (itineraries, proposals, packages, summary, ratings, ranking)
│   │   ├── Interfaces/         # IItineraryRepository, IItineraryService, IExperiencePackageService, IExperienceRatingService, IExperienceRankingService
│   │   └── Services/           # ItineraryService, ExperiencePackageService, ExperienceRatingService, ExperienceRankingService orchestration
│   ├── Infrastructure/         # Persistence layer (EF Core 8, Npgsql, PostgreSQL mapping)
│   │   ├── Persistence/        # ApplicationDbContext, EF Core configurations
│   │   └── Repositories/       # ItineraryRepository, ExperienceProposalRepository, ExperiencePackageRepository, ExperienceRatingRepository
│   └── Api/                    # Presentation layer (ASP.NET Core REST API, Swagger/OpenAPI)
│       └── Controllers/        # ItinerariesController, ExperienceProposalsController, ExperiencePackagesController, PublicCatalogController
├── tests/
│   ├── Domain.Tests/           # Unit and service test suite (337 automated tests)
│   └── Api.IntegrationTests/   # ASP.NET Core + PostgreSQL integration & API contract test suite (82 tests)
└── Postman/
    ├── Itineraries_US01.postman_collection.json # Postman collection for US01
    ├── Itineraries_US02.postman_collection.json # Postman collection for US02
    ├── Itineraries_US03.postman_collection.json # Postman collection for US03
    ├── Itineraries_US04.postman_collection.json # Postman collection for US04
    ├── Itineraries_US05.postman_collection.json # Postman collection for US05
    ├── Itineraries_US06.postman_collection.json # Postman collection for US06
    ├── Itineraries_US07.postman_collection.json # Postman collection for US07
    ├── Itineraries_US08.postman_collection.json # Postman collection for US08
    ├── Itineraries_US09.postman_collection.json # Postman collection for US09
    ├── Itineraries_US10.postman_collection.json # Postman collection for US10
    ├── Itineraries_US11.postman_collection.json # Postman collection for US11
    ├── Itineraries_US12.postman_collection.json # Postman collection for US12
    ├── Itineraries_US13.postman_collection.json # Postman collection for US13
    └── Itineraries_US14.postman_collection.json # Postman collection for US14
```

### Key Patterns Applied
- **State Pattern**: The `Itinerary` aggregate encapsulates its lifecycle state (`Draft`, `Published`) via `IItineraryState` (`DraftState`, `PublishedState`), and its operator participation state (`Closed`, `Open`) via `IParticipationState` (`ClosedParticipationState`, `OpenParticipationState`) as orthogonal state machines.
  - In `DraftState`, public catalog visibility is strictly prohibited (`IsVisibleInPublicCatalog = false`), and stops can be edited and reordered (`CanEditStops = true`).
  - In `PublishedState`, `IsVisibleInPublicCatalog = true`, and stop modifications are prohibited (`CanEditStops = false`).
  - Upon publication, participation remains `ClosedParticipationState` (`CanAcceptProposals = false`), strictly fulfilling US04 AC06 and preparing the domain for US06.
- **Result Pattern**: Domain validations and operations return a strongly-typed `Result<T>` containing explicit error messages rather than throwing exceptions for expected business rule violations.
- **Repository Pattern**: Decouples application logic from data access technologies (Entity Framework Core).

---

## 🚀 Quick Start Guide

### Prerequisites
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- [Docker Desktop](https://www.docker.com/products/docker-desktop/) (no local PostgreSQL installation required)

### 1. Start the Database Container
Run PostgreSQL 16 via Docker Compose:
```bash
docker compose up -d
```
The database will be initialized on port `5432` with credentials:
- **User**: `postgres`
- **Password**: `postgrespassword`
- **Database**: `itineraries_db`

### 2. Run the Automated Test Suite
Run the unit, service and integration tests:
```bash
dotnet test ProjectSPM.sln
```
*The suite includes 419 tests (337 domain and service tests + 82 API contract and PostgreSQL integration tests).*

### 3. Launch the Backend API
Start the ASP.NET Core Web API:
```bash
dotnet run --project src/Api/Api.csproj --launch-profile "http"
```
The API starts listening on **`http://localhost:5207`**.
The database schema (`itineraries`, `itinerary_stops`, `itinerary_segments`, `itinerary_participation_history`, `experience_proposals`, `experience_time_slots`, `experience_packages`, `experience_package_versions`, `experience_package_version_items`, and `experience_ratings` tables) is migrated automatically on first run via `Migrate()`.

---

## 🧪 Testing the API

### Option A: Interactive Swagger UI
Open your browser and navigate to:
**[http://localhost:5207/swagger](http://localhost:5207/swagger)**

### Option B: Postman Collections
Collections located in the `Postman/` directory:
- **`Itineraries_US01.postman_collection.json`**:
  1. **Create Draft Itinerary**: Sends valid payload with `X-Editor-Id` header (auto-saves ID as a variable).
  2. **Reopen Saved Draft**: Retrieves the saved draft by ID (verifies AC05).
  3. **Validation Failure (Missing Fields)**: Tests missing mandatory fields (verifies AC04 and `400 Bad Request`).
  4. **Public Catalog**: Verifies that drafts do not appear in public listings (verifies AC02).
- **`Itineraries_US02.postman_collection.json`**:
  1. **Add Stop to Draft**: Adds geolocated stop (verifies AC01, AC02 and `201 Created`).
  2. **Get Itinerary Stops**: Retrieves all fixed stops for map visualization (verifies AC02).
  3. **Update Stop**: Modifies existing stop data (verifies AC03).
  4. **Validation Failure (Coordinates Out of Range)**: Validates lat [-90, 90] / lon [-180, 180] (verifies AC04 and `400 Bad Request`).
  5. **Unauthorized Editor Modification**: Rejects non-owners (verifies AC05 and `403 Forbidden`).
- **`Itineraries_US03.postman_collection.json`**:
  1. **Create Draft and Add Three Stops**: Sets up the itinerary and verifies that each new stop is appended.
  2. **Reorder Stops**: Saves a new sequence and checks that the stop data is preserved (verifies AC01 and AC05).
  3. **Validation Failure (Duplicate Stop)**: Rejects a repeated stop ID (verifies AC03 and `400 Bad Request`).
  4. **Read Saved Order**: Retrieves the saved sequence and verifies that the rejected request did not change it (verifies AC02, AC03 and AC05).
  5. **Read Consecutive Segments**: Retrieves the segments in the new sequence (verifies AC04).
- **`Itineraries_US04.postman_collection.json`**:
  1. **Create Draft Itinerary**: Creates a new draft route.
  2. **Validation Failure (No Stops)**: Verifies prerequisite check (at least 2 stops required, returns `400 Bad Request`).
  3. **Add First Stop**: Adds 1 stop.
  4. **Validation Failure (Single Stop)**: Verifies rejection when only 1 stop is present (verifies AC01, AC05).
  5. **Add Second Stop**: Reaches the minimum of two valid fixed stops.
  6. **Unauthorized Editor Publish**: Rejects non-responsible editor with `403 Forbidden` (verifies AC05).
  7. **Confirm Publication**: Responsible editor publishes itinerary; transitions from `Draft` to `Published`, keeps participation `Closed` (verifies AC01, AC02, AC06).
  8. **Browse Public Catalog as Tourist**: Verifies published route is listed in public catalog without auth (verifies AC03).
  9. **Read Stops in Saved Order**: Verifies stops retain their publication sequence (verifies AC04).
  10. **Prevent Modification**: Verifies editing stops on published itineraries is blocked with `400 Bad Request` (verifies AC04).
- **`Itineraries_US05.postman_collection.json`**:
  1. **Empty Catalog Message**: Verifies an understandable message is displayed when no itineraries are published (verifies AC05).
  2. **Create Draft Itinerary**: Creates a draft route for setup.
  3. **Attempt to Open Draft via Public View**: Verifies drafts cannot be accessed through public views, returns `404 Not Found` (verifies AC04).
  4. **Add Stops and Publish**: Populates draft with fixed stops and publishes it.
  5. **Browse Public Catalog Without Auth**: Lists published itineraries with title, theme, and description without authentication (verifies AC01, AC02).
  6. **Open Unified Itinerary Detail**: Tourist opens published itinerary receiving description, ordered stops, and map coordinates in a single call (verifies AC03).
- **`Itineraries_US06.postman_collection.json`**:
  1. **Setup Draft, Stops & Publish**: Creates a draft itinerary with 3 stops, verifies opening participation on a Draft is rejected (`400 Bad Request`), publishes it, and retrieves persisted detailed segments (`segment1Id`, `segment2Id`).
  2. **Reject Proposal While Closed**: Verifies operator proposal submission is rejected with explanatory message (`400 Bad Request`, verifies AC03).
  3. **Unauthorized Editor Rejection**: Verifies non-responsible editor cannot modify participation (`403 Forbidden`, verifies AC05).
  4. **Open Participation & Submit Proposal**: Responsible editor opens participation (AC01, AC04), and authenticated operator submits a proposal linked to a segment (verifies AC02 and `201 Created`).
  5. **Close Participation & Verify Catalog**: Editor closes participation without altering `Published` status (AC04), subsequent proposals are rejected (AC03), and public detail remains accessible.
  6. **Audit History**: Retrieves chronological participation state transitions with editor, date, and time (verifies AC06).
- **`Itineraries_US07.postman_collection.json`**:
  1. **Setup**: Creates and publishes an itinerary, then opens participation and reads its segments (AC01, AC08).
  2. **Submit Experiences**: Tests free and paid proposals, schedules, duration and invalid inputs (AC02–AC07).
  3. **Check Visibility and Price**: Checks that pending proposals are hidden and only the owner can change the price. The integration test seeds an approved proposal for AC09 and AC10.
- **`Itineraries_US08.postman_collection.json`**:
  1. **Setup**: Creates two published itineraries, opens participation and submits a paid proposal with weekly time slots.
  2. **Preview and Copy**: Copies the proposal to another segment of the same itinerary and edits the title when copying to the second itinerary (AC01–AC03).
  3. **Check Independence and Rejections**: Changes the copy's price, verifies the original is unchanged and tests invalid edits, ownership and destination restrictions (AC02, AC04–AC06).
- **`Itineraries_US09.postman_collection.json`**:
  1. **Setup**: Creates and publishes an itinerary, opens participation, and submits two paid proposals (20 EUR and 30 EUR).
  2. **Validation & Creation**: Rejects non-approved proposals (`400 Bad Request`), approves both proposals via `POST /api/itineraries/{id}/proposals/{proposalId}/approve` (`X-Editor-Id`), rejects a package price `>= sum` with the dynamic max allowed price (`49.99 EUR`), and creates a valid package in `PendingApproval` v1 (AC01–AC03).
  3. **Read, Update, Auth & Soft-Delete**: Lists and inspects operator packages, verifies pending packages are hidden from `public-catalog/{id}`, updates the pending package in place, rejects delete by another operator (`403 Forbidden`), and soft-deletes as `Withdrawn` by the owner (AC07).
- **`Itineraries_US10.postman_collection.json`**:
  1. **Setup**: Creates and publishes an itinerary, opens participation, submits and approves 3 paid proposals, creates and approves package v1 (`40 EUR`).
  2. **Versioned Modification & Moderation**: Submits partial modification v2 (`AC01`, `AC02`), verifies second pending modification is rejected with `409 Conflict` (`AC06`), rejects v2 with reason while v1 stays active (`AC03`, `AC08`), submits v3 absorbing proposal 3, and approves v3 (archives v1).
  3. **Tourist Summary & AC07 Recovery**: Evaluates `POST /api/itineraries/public-catalog/{id}/personalization/summary` migrating v1 → v3 with `isModified: true`, previous/new price, updated cost, and auto-removed absorbed proposal (`AC04`, `AC05`). Withdraws proposal 1, submits fixing v4, approves v4, and confirms selectability is restored (`AC07`).

- **`Itineraries_US11.postman_collection.json`**:
  1. **Setup**: Creates and publishes an itinerary, opens participation and submits proposals with and without a cancellation deadline (`AC01`, `AC03`).
  2. **Validation & Ownership**: Rejects invalid deadlines and unauthorized updates, then checks the original value in the copy preview (`AC02`, `AC07`).
  3. **Approval & Tourist Summary**: Changes an approved deadline from 24 to 12 hours, checks the public catalog and summary, then sets zero hours and removes the deadline (`AC03`–`AC06`).

- **`Itineraries_US12.postman_collection.json`**:
  1. **Setup**: Creates and publishes an itinerary, opens participation and approves a Monday wine tasting with a 24-hour cancellation deadline. The collection calculates future visit dates at runtime.
  2. **Planning & Validation**: Plans, reschedules and clears a visit. Checks the expiry and rejects invalid slots, past dates, duplicate visits and unselected experiences (`AC01`–`AC04`, `AC06`).
  3. **Deselection & New Personalization**: Checks the warning after expiry, verifies that removal resets the cost and confirms that later requests retain no dates or warnings. Clears the deadline and verifies unlimited cancellation (`AC02`, `AC05`, `AC07`).

- **`Itineraries_US13.postman_collection.json`**:
  1. **Setup & Validation**: Creates and publishes an itinerary, opens participation, submits a proposal and verifies pending proposals and invalid scores/comments (`<1`, `>5`, non-integer, `>500` chars) are rejected (`AC02`, `AC03`).
  2. **Anonymous Ratings & Summary**: Approves the proposal, checks the empty summary (`null` / `0`), creates and updates a rating from Session 1, adds a second rating from Session 2, and verifies the rounded average and count (`AC01`, `AC04`, `AC06`, `AC08`).
  3. **Moderation & Deletion**: Rejects comment moderation from an unauthorized editor (`403 Forbidden`), hides a comment as the responsible editor while keeping the score in the summary, verifies `GET .../ratings` masks the hidden comment, and deletes Session 1's rating (`204 No Content`, `AC05`, `AC07`).

- **`Itineraries_US14.postman_collection.json`**:
  1. **Setup & Default Order**: Creates and publishes an itinerary, opens participation, verifies `isRankingEnabled: false` by default, approves 4 experiences and adds ratings (`AC01`). Consults `GET /api/itineraries/public-catalog/{id}` confirming US21 order with `position: null` and real rating stats (`AC06`, `AC07`).
  2. **Authorization & Ranking**: Rejects enabling ranking by an unauthorized editor (`403 Forbidden`, `AC08`), enables ranking as the responsible editor, and verifies sorting by average score, rating-count tie-break, unrated placement at the bottom with `averageScore: null`, and `position: 1..4` (`AC02`–`AC04`, `AC06`).
  3. **Dynamic Recalculation & Disable**: Withdraws the top-ranked experience and verifies immediate removal and position shift (`AC05`), then disables ranking to restore the default US21 order (`AC01`, `AC07`).

---

## 📋 Backlog & Acceptance Criteria Coverage

### US01: Thematic Itinerary Creation (Draft Status)
> *As an editor, I want to create a new thematic itinerary in draft status so that I can progressively define its contents before publication.*

| Criterion | Description | Implementation Details |
|---|---|---|
| **AC01** | Authenticated editor creates an itinerary with title, theme, description, and geographic area. | `POST /api/itineraries` validates mandatory domain attributes and captures editor identity via `X-Editor-Id` header or body. |
| **AC02** | On creation, itinerary is assigned `Draft` status and is excluded from the public catalog. | Enforced by the **State Pattern** (`DraftState.IsVisibleInPublicCatalog = false`) and filtered in `GET /api/itineraries/public-catalog`. |
| **AC03** | System assigns a unique identifier and records responsible editor. | Generates a unique `Guid` and sets `ResponsibleEditorId`. |
| **AC04** | If a mandatory field is missing or invalid, system rejects and does not persist. | Validates all required inputs; returns `400 Bad Request` with exact validation messages without touching the DB. |
| **AC05** | Editor can reopen the draft and retrieve previously saved data. | `GET /api/itineraries/{id}` reconstructs and returns all previously stored itinerary data from PostgreSQL. |

### US02: Add and Edit Geolocated Fixed Stops
> *As an editor, I want to add and edit the geolocated fixed stops of an itinerary, so that I can identify the places of interest that make up the route.*

| Criterion | Description | Implementation Details |
|---|---|---|
| **AC01** | For a draft itinerary, editor adds a stop specifying name, description, and coordinates. | `POST /api/itineraries/{id}/stops` creates and attaches `ItineraryStop` to draft itinerary. State pattern prevents modification in non-draft states. |
| **AC02** | Added stop appears in the itinerary's stops list and map representation. | `GET /api/itineraries/{id}/stops` returns all stops with coordinates for map display and list views. |
| **AC03** | Editor can edit a stop's data and see changes after saving. | `PUT /api/itineraries/{id}/stops/{stopId}` updates and persists name, description, latitude, and longitude. |
| **AC04** | System rejects coordinates outside valid ranges (lat: [-90, 90], lon: [-180, 180]). | Domain validation inside `ItineraryStop` rejects invalid/NaN coordinates and missing mandatory fields with `400 Bad Request`. |
| **AC05** | Unauthorized editor cannot modify the itinerary's stops. | Authorization check `IsAuthorizedEditor` matches caller `X-Editor-Id` against `ResponsibleEditorId`; rejects with `403 Forbidden`. |

### US03: Define and Modify the Order of Fixed Stops
> *As an editor, I want to define and modify the order of an itinerary’s fixed stops, so that I can establish the sequence in which the places of interest are to be visited.*

| Criterion | Description | Implementation Details |
|---|---|---|
| **AC01** | Editor can set an explicit sequence for fixed stops in a draft itinerary. | `PUT /api/itineraries/{id}/stops/order` accepts the ordered `stopIds` from the responsible editor. The State Pattern restricts changes to drafts. |
| **AC02** | After reordering and saving, stops are displayed in the chosen order. | `GET /api/itineraries/{id}/stops` returns stops sorted by the persisted `Position`. |
| **AC03** | The sequence cannot contain duplicates or references to stops outside the itinerary. | Domain validation requires every stop to appear exactly once. Invalid sequences return `400 Bad Request` and preserve the saved order. |
| **AC04** | Segments are recalculated between consecutive stops. | `GET /api/itineraries/{id}/segments` derives each segment from a pair of consecutive stops in the saved order. |
| **AC05** | Reordering preserves each stop’s descriptive and geographic data. | The reorder operation updates only `Position`. |

### US04: Publish Thematic Itinerary
> *As an editor, I want to publish an itinerary while keeping the order of the defined fixed stops, so that tourists can browse the route I designed.*

| Criterion | Description | Implementation Details |
|---|---|---|
| **AC01** | Only an itinerary with title, theme, description and at least two valid fixed stops can be published. | `Publish()` enforces non-empty title, theme, description and validates `_stops.Count >= 2`. |
| **AC02** | When the editor confirms publication, the status changes from `Draft` to `Published`. | State pattern transition via `TransitionTo(new PublishedState())`; `Status` is set to `Published`. |
| **AC03** | A published itinerary appears in the catalog that tourists can browse. | `PublishedState.IsVisibleInPublicCatalog = true`; included in `GET /api/itineraries/public-catalog`. |
| **AC04** | The tourist sees exactly the fixed stops and their order as saved at the time of publication. | Fixed stop positions and order are preserved; modifying stops on published itineraries is prevented by the State pattern (`CanEditStops = false`). |
| **AC05** | The system prevents publication and shows shortcomings if prerequisites are not met. | Returns descriptive domain errors and `400 Bad Request` without updating DB; unauthorized editors receive `403 Forbidden`. |
| **AC06** | Publication does not automatically open the itinerary to participation by operators. | Itinerary's `ParticipationStatus` remains `ParticipationStatus.Closed` upon publication, ready for US06. |

### US05: Browse Published Thematic Itineraries
> *As a tourist, I want to browse the published thematic itineraries, so that I can find visit routes consistent with my interests.*

| Criterion | Description | Implementation Details |
|---|---|---|
| **AC01** | The tourist can view the list of itineraries in Published status without authenticating. | `GET /api/itineraries/public-catalog` returns published itineraries without requiring authentication headers. |
| **AC02** | For each itinerary, at least title, theme and a short description are shown. | `ItineraryResponse` within `PublicCatalogResponse.Items` presents title, theme, and description. |
| **AC03** | When opening an itinerary, the tourist sees description, fixed stops in order, and map positions. | `GET /api/itineraries/public-catalog/{id}` returns unified `PublicItineraryDetailResponse` with metadata and ordered stops with coordinates. |
| **AC04** | Itineraries in Draft status do not appear in the list and cannot be browsed through public views. | `PublishedState` filters drafts out of catalog; public view endpoint rejects drafts with `404 Not Found`. |
| **AC05** | When there are no published itineraries, system shows an understandable message instead of an empty list without explanation. | `PublicCatalogResponse.Message` returns `"No published itineraries available at this time."` when items count is 0. |

### US06: Open Itinerary to Participation by Economic Operators
> *As an editor, I want to open an itinerary to participation by economic operators, so that they can propose optional experiences to associate with its segments.*

| Criterion | Description | Implementation Details |
|---|---|---|
| **AC01** | The editor can set the participation status of a published itinerary to `Open`. | `POST /api/itineraries/{id}/participation/open` (and `PUT /api/itineraries/{id}/participation`) transitions `IParticipationState` to `OpenParticipationState` on published itineraries only. |
| **AC02** | When participation is `Open`, operators can submit proposals referring to the itinerary’s segments. | `POST /api/itineraries/{id}/segments/{segmentId}/proposals` validates `OpenParticipationState` and persists `ExperienceProposal` linked to the segment. |
| **AC03** | When participation is `Closed`, the system rejects new proposals with an explanatory message. | `ClosedParticipationState.ValidateProposalSubmission()` rejects submissions with `"Participation for this itinerary is closed. New experience proposals cannot be submitted."`. |
| **AC04** | The itinerary’s `Published` status does not change following the opening or closing of participation. | `IItineraryState` and `IParticipationState` operate as orthogonal state machines; `Status` remains `Published`. |
| **AC05** | Changing the participation status is allowed only to an authorized editor. | `IsAuthorizedEditor` / domain owner check enforces `ResponsibleEditorId` match; unauthorized callers receive `403 Forbidden`. |
| **AC06** | The system retains editor, date and time of every participation status change. | `ItineraryParticipationHistoryEntry` records `EditorId`, `PreviousStatus`, `NewStatus`, and `ChangedAtUtc` in `itinerary_participation_history`, exposed via `GET /api/itineraries/{id}/participation/history`. |

### US07: Propose an Experience on an Itinerary Segment
> *As an economic operator, I want to propose an experience with its description, location, price, schedule and duration on a specific segment of an open itinerary, so that I can offer my services to tourists along that route.*

| Criterion | Description | Implementation Details |
|---|---|---|
| **AC01** | The operator selects an open itinerary and one of its segments. | Use `GET /api/itineraries/open-for-participation` with `X-Operator-Id` and `GET /api/itineraries/{id}/segments/details`. |
| **AC02** | A proposal requires a title, description, coordinates, segment and pricing type. | `POST /api/itineraries/{id}/segments/{segmentId}/proposals` validates the segment and requires explicit `Free` or `Paid` pricing. |
| **AC03** | Free experiences cost zero. Paid experiences require a positive price in euros per person. | `ExperienceProposal` normalizes free prices to zero and validates paid amounts before saving. |
| **AC04** | Invalid or missing paid prices are rejected. | JSON binding and domain validation return `400 Bad Request` for invalid amounts. |
| **AC05** | Weekly time slots and duration are optional. | Each slot has a day name and local `startTime` and `endTime` in `HH:mm` or `HH:mm:ss` format. Starts precede ends. Same-day slots may touch but cannot overlap. Duration is a positive integer in minutes. |
| **AC06** | Valid proposals await approval and belong to the operator. | The API records `X-Operator-Id` and returns `201 Created` with `PendingApproval`. |
| **AC07** | Invalid submissions identify the fields to correct and save nothing. | Validation returns errors before the repository saves the proposal and its time slots. |
| **AC08** | Closed itineraries reject submissions. | The existing participation state validates submissions before creation. |
| **AC09** | Tourists can view approved experiences before selection. | `GET /api/itineraries/public-catalog/{id}` includes selectable experiences with segment ID, price, time slots and duration. |
| **AC10** | A price change requires renewed approval. | The owner sends `pricingType` and `price` to `PUT /api/itineraries/{id}/proposals/{proposalId}/price`. An effective change returns an approved proposal to `PendingApproval`. |

### US08: Copy an Experience Proposal to Another Segment
> *As an economic operator, I want to copy my proposal to another segment, so that I can offer the same experience in several places without re-entering all its details.*

| Criterion | Description | Implementation Details |
|---|---|---|
| **AC01** | The owner can copy a proposal in any state to another segment of the same or a different open itinerary. | `POST /api/itineraries/{sourceItineraryId}/proposals/{proposalId}/copy/{targetItineraryId}/segments/{targetSegmentId}` checks `X-Operator-Id` and `CanBeCopiedByOperator`. |
| **AC02** | The owner can preview and edit the original details before submission. | `GET /api/itineraries/{sourceItineraryId}/proposals/{proposalId}/copy` returns the editable fields. POST `{}` to keep all values or send only the changes. Use `durationMinutes: null` or `timeSlots: []` to clear them. US07 validation applies. |
| **AC03** | The copy belongs to the operator and the selected segment. The original remains unchanged. | The API returns `201 Created` with a new proposal ID and `PendingApproval` status. |
| **AC04** | The original segment cannot be the destination. | `ExperienceProposal.ValidateCopy()` rejects the same segment with an explanatory `400 Bad Request`. |
| **AC05** | Unauthorized copies, missing segments and closed itineraries are rejected. | A missing or different operator receives `403 Forbidden`. An invalid segment or closed participation returns `400 Bad Request` without saving a copy. |
| **AC06** | The copy records its origin and time and remains independent of the original. | `SourceProposalId` and `CopiedAtUtc` link the proposals. Each has its own state, price and time slots. |

### US09: Group Experiences into a Package
> *As an economic operator, I want to group two or more of my experiences of the same segment into a package with a single price, so that tourists can choose a more convenient combined offer.*

| Criterion | Description | Implementation Details |
|---|---|---|
| **AC01** | Owning operator creates a package with a name and 2+ own `Approved` proposals on the same segment. | `POST /api/itineraries/{itineraryId}/segments/{segmentId}/packages` via `ExperiencePackagesController`. Uses `ExperiencePackage` + `ExperiencePackageVersion` (ready for US10 versioning) and enforces `Published` + `Open` participation with PostgreSQL `FOR SHARE` row locks. |
| **AC02** | The price per person must be numeric, positive and lower than the sum of the included experiences. | For missing, non-numeric or invalid prices, the API returns `400 Bad Request` with the maximum allowed price (the lower of `sum - 0.01` and `99,999,999.99` EUR). If no positive discounted price is possible, the response explains why. |
| **AC03** | New packages await editor approval (US18, US19). | Version 1 starts in `PendingApproval`. EF Core checks the PostgreSQL `xmin` value to detect edits between loading and saving an approval. |
| **AC04** | Tourist selects/deselects approved package as a single choice; included experiences cannot also be selected individually. | `GET /api/itineraries/public-catalog/{id}` returns selectable packages in `Packages`; `Itinerary.EvaluateTouristSelection` enforces mutual exclusion. |
| **AC05** | Total cost counts package price once; summary reports package and included experiences. | `PublicExperiencePackageResponse.IncludedExperiences` exposes included items and `EvaluateTouristSelection` counts package price exactly once. |
| **AC06** | If an included experience is withdrawn or returned to `PendingApproval`, package is non-selectable until updated; existing selections flagged unavailable. | Persisted `RequiresUpdate` flag (with reason and timestamp) set via `Itinerary.MarkPackagesRequiringUpdateForProposal` (wired into US07 `UpdateProposalPriceAsync`), keeping the package non-selectable until explicitly updated and re-approved (US10 AC07 `ClearRequiresUpdate()`). Dynamic status/price checks remain as a safety net. `EvaluateTouristSelection` reports `UnavailablePackages`. |
| **AC07** | Operators can include only their own experiences. Only the owner can edit or delete a package. | Unauthorized requests return `403 Forbidden`. `PUT` edits a pending version and returns `409 Conflict` if approval intervenes, even when only the experience list changes. `DELETE` marks the package as `Withdrawn` even when participation is closed. |

### US10: Modify an Approved Experience Package
> *As an economic operator, I want to modify one of my already approved packages (name, price, included experiences), so that the offer stays up to date without being interrupted during the review.*

| Criterion | Description | Implementation Details |
|---|---|---|
| **AC01** | Owning operator modifies name, price, or included experiences of an approved package; US09 constraints apply. | `POST /api/itineraries/{itineraryId}/packages/{packageId}/modifications` (`X-Operator-Id`, requires `Published` + `Open` participation) supports partial updates inheriting omitted fields from the active `Approved` version and rejects no-op changes unless `RequiresUpdate` is true. |
| **AC02** | Modification creates a new version in `PendingApproval`; previous version stays `Approved` and selectable until approved. | Creates version `N+1` in `PendingApproval` while `ActiveApprovedVersion` remains `Approved` and exposed in `GET /api/itineraries/public-catalog/{id}` (now including `versionNumber`). |
| **AC03** | Editor approval replaces previous version (`Archived`, non-selectable); rejection keeps previous active with reason. | Minimal moderation endpoints on `ExperiencePackagesController` (`GET .../packages/moderation`, `POST .../versions/{versionId}/approve`, `POST .../versions/{versionId}/reject`, `X-Editor-Id`). Approval runs inside a PostgreSQL transaction with `FOR UPDATE`/`FOR SHARE` locks, archiving the previous version and saving before approving the new version. |
| **AC04** | The summary flags a replaced package, shows both prices and uses the new price in the total. | For each entry in `selectedPackages`, send `packageId` and the original catalog `versionNumber` as `selectedVersionNumber` to `POST /api/itineraries/public-catalog/{id}/personalization/summary`. Missing versions and null entries return `400 Bad Request`. The summary uses the active version, sets `isModified` for replacements and removes individual selections now included in the package. |
| **AC05** | Tourist can deselect the modified package like any other choice; no confirmation, booking, or payment required. | Removing the package from the summary request drops it cleanly with no confirmation/booking/payment side effects. |
| **AC06** | Only one modification can await approval per package. | `TrySavePackageModificationAsync` locks the package and checks the latest version number and status. A pending modification or a stale version number returns `409 Conflict`. A unique index also prevents multiple pending versions. |
| **AC07** | Package made non-selectable because an included experience was withdrawn becomes selectable again when a fixing modification is approved. | `POST /api/itineraries/{id}/proposals/{proposalId}/withdraw` (`X-Operator-Id`) marks affected approved packages `RequiresUpdate = true`. Approving a valid replacement modification clears `RequiresUpdate` via `ClearRequiresUpdate()` and restores selectability. |
| **AC08** | System retains author, date, time, and outcome of every version; only owning operator can modify the package. | Every `ExperiencePackageVersion` stores `AuthorOperatorId`, `CreatedAtUtc`, `ReviewedByEditorId`, `ReviewedAtUtc`, and `OutcomeReason`. Only the owner can request changes and only the responsible editor can approve or reject them (`403 Forbidden`). |

### US11: Set an Experience Cancellation Deadline
> *As an economic operator, I want to set a cancellation deadline for my experiences so that tourists know how long they can cancel before the experience starts.*

| Criterion | Description | Implementation Details |
|---|---|---|
| **AC01** | Set a deadline in whole hours before the experience starts. | Supply `cancellationDeadlineHours` when submitting a proposal or use `PUT /api/itineraries/{id}/proposals/{proposalId}/cancellation-deadline` with `{"cancellationDeadlineHours": 24}`. Zero allows cancellation until the start. |
| **AC02** | Reject negative, fractional or non-numeric values without changing the proposal. | JSON binding and domain validation return `400 Bad Request`. A PostgreSQL check constraint also rejects negative values. |
| **AC03** | Without a deadline, cancellation is always allowed. | Omit the field on creation or explicitly send `null` to remove a deadline. Copies inherit the original value unless overridden. The PUT request requires the field. |
| **AC04** | Changes preserve approval and appear on subsequent reads. | `ExperienceProposal.UpdateCancellationDeadline` uses `State.CanBeModifiedByOperator` for `PendingApproval` and `Approved` proposals and preserves the current state. |
| **AC05** | Show the deadline in tourist details and the personalization summary. | `GET /api/itineraries/public-catalog/{id}` and `POST /api/itineraries/public-catalog/{id}/personalization/summary` expose the value for individual and packaged experiences. |
| **AC06** | The deadline is informational only. | It leaves prices and package availability unchanged and triggers no bookings, payments or penalties. |
| **AC07** | Only the owning operator can change a deadline. | The service checks `X-Operator-Id` against the proposal owner and returns `403 Forbidden` for missing or unauthorized operators. |

### US12: Plan Visits and Check Cancellation Deadlines
> *As a tourist, I want to indicate the planned date and time of my visit and know until when I can cancel each selected experience, so that I know how long I can change my choices.*

| Criterion | Description | Implementation Details |
|---|---|---|
| **AC01** | Plan a visit for an individual or packaged experience. | `POST /api/itineraries/public-catalog/{id}/personalization/summary` accepts optional `plannedVisits` entries with `experienceId` and `plannedDateTime` (e.g. `2030-01-07T09:00:00+02:00`). Use an explicit UTC offset or `Z`. The local weekday and time must match a US07 slot if defined, including its start and excluding its end. |
| **AC02** | Calculate the cancellation expiry. | `PlannedVisit` subtracts the US11 deadline in hours from the planned start. Zero hours means expiry at the start. Without a deadline, cancellation is always possible and the expiry is `null`. |
| **AC03** | Report the current cancellation status. | The status is `Cancellation still possible` up to and including the expiry, then `Cancellation deadline expired`. The service reads the clock once per summary. |
| **AC04** | Show visit details in the summary. | Each selected experience and each included package experience returns `plannedDateTime`, `cancellationExpiry` and `cancellationStatus`. With a deadline but no planned date, expiry and status are `null`. When a package changes or becomes unavailable, dates for experiences that remain selected are kept. Dates for items lost from the originally selected version are ignored. |
| **AC05** | Allow deselection even after expiry. | Remove the experience or package from the selection and send its previous visit dates in `deselectedVisits` using the same entry format. The response lists expired visits in `cancellationWarnings` and excludes removed items from the total, even if an operator has since withdrawn an experience. |
| **AC06** | Reject past dates and recalculate after edits. | A past date in `plannedVisits` returns `400 Bad Request`. Replace a visit to reschedule it or omit its entry to clear the date while keeping the experience selected. |
| **AC07** | Keep dates within the current personalization. | The client supplies the current selection and dates on each request. The service stores no visit data and the public catalog contains no personal dates. |

### US13: Rate an Approved Experience
> *As a tourist, I want to rate an approved experience with a score and an optional comment, so that my opinion contributes to the ranking of the experiences.*

| Criterion | Description | Implementation Details |
|---|---|---|
| **AC01** | Rate an `Approved` experience with an integer score `1–5` and optional comment without registering. | `POST /api/itineraries/{id}/proposals/{proposalId}/ratings` accepts `X-Session-Id`, `score`, and optional `comment`. `GET .../ratings` returns ratings with hidden comments masked. |
| **AC02** | Reject scores outside `1–5`, non-integer, missing, and non-`Approved` experiences. | JSON binding, domain validation, and PostgreSQL check constraint (`CK_experience_ratings_Score`) return `400 Bad Request` without saving. |
| **AC03** | Comment cannot exceed 500 characters. | Enforced in `ExperienceRating` and in PostgreSQL (`character varying(500)`). |
| **AC04** | Rating is tied to an anonymous session; resubmission updates the previous rating. | Unique index on `(ExperienceProposalId, SessionId)`. `ExperienceRating.Update` updates the row in place; resubmitting an unchanged hidden comment preserves moderation. Concurrent duplicate inserts return `409 Conflict`. |
| **AC05** | Tourist can delete their own rating from the same session. | `DELETE /api/itineraries/{id}/proposals/{proposalId}/ratings` with `X-Session-Id` returns `204 No Content` (or `404` if missing / `400` if empty session). |
| **AC06** | Return average score (one decimal digit) and rating count; `null` and `0` when unrated. | `GET /api/itineraries/{id}/proposals/{proposalId}/ratings/summary` validates itinerary/proposal ownership (`404` on mismatch) and computes exact `decimal` aggregation rounded to 1 decimal place (`MidpointRounding.AwayFromZero`). |
| **AC07** | Competent editor can hide an inappropriate comment with a reason; score remains counted. | `PUT /api/itineraries/{id}/proposals/{proposalId}/ratings/{ratingId}/hide-comment` with `X-Editor-Id` (`RequireEditorHeader` filter) verifies itinerary ownership and proposal membership (preventing cross-itinerary IDOR). Hidden comments return `comment: null` in responses while keeping the score in summaries. |
| **AC08** | No verification of actual visit or tourist uniqueness. | Anonymous session-based model requires no booking or account. |

### US14: Enable Segment Experience Ranking
> *As an editor, I want to enable for a segment the ranking of experiences based on tourists’ ratings, so that visitors immediately identify the most appreciated proposals.*

| Criterion | Description | Implementation Details |
|---|---|---|
| **AC01** | Competent editor can enable or disable ranking for a segment; disabled by default. | `ItinerarySegment.IsRankingEnabled` defaults to `false`. `PUT /api/itineraries/{id}/segments/{segmentId}/ranking/enable` and `.../disable` return `ItinerarySegmentDetailResponse`. |
| **AC02** | When enabled, `Approved` experiences are sorted by decreasing average score. | `ExperienceRankingService` aggregates ratings in a single SQL `GROUP BY` query and orders descending by `AverageScore`. |
| **AC03** | Ties break by rating count, earliest approval date, then alphabetical title. | `ExperienceProposal.ApprovedAtUtc` is stamped from `TimeProvider` on approval. Sorting uses `AverageScore` desc → `RatingCount` desc → `ApprovedAtUtc` asc → `Title` asc (`OrdinalIgnoreCase`) → `Id` asc. |
| **AC04** | Unrated experiences sit at the bottom ordered by approval date with no score. | Sorted after rated items with `averageScore: null` and `ratingCount: 0`. |
| **AC05** | Calculated dynamically on every consultation; withdrawn/pending leave immediately. | `PublicCatalogService` filters `State.IsSelectableByTourist` on every read; withdrawn or price-changed proposals drop out immediately. |
| **AC06** | Public consultation returns position, average score and rating count. | `GET /api/itineraries/public-catalog/{id}` returns `position` (`1..N` when ranking enabled, `null` when disabled), `averageScore`, and `ratingCount` on experiences and package `includedExperiences`. |
| **AC07** | When disabled, the default US21 order applies. | When no segment enables ranking, exact repository order is preserved across segments with `position: null`. With mixed segments, segments are ordered by `segment.Position` and only enabled segments are ranked. |
| **AC08** | Only the competent editor can enable or disable ranking. | `[RequireEditorHeader]` returns `403 Forbidden` when `X-Editor-Id` is missing; `ItineraryService` rejects non-owners with `403 Forbidden`. |
