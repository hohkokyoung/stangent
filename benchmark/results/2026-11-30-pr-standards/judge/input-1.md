# Instructions

You judge findings for a benchmark (bar 3, D558): an agent checked pull requests against the repo's committed rule files
and reported places where a line the PR adds breaks a rule. For each finding below you get the rule file it quotes (once,
above), the rule's words, the agent's reason, and the line (`>>` marks it) with the code around it.

Answer for every finding:

- `verdict`: `true` if that line really breaks that rule (the rule clearly applies to the code the line is in, and the line
  clearly goes against it), `false` if it doesn't (the rule doesn't apply there, the line follows it, or the reason misreads
  the code).
- `why`: one sentence.

Judge each finding on its own; you don't know how the changes were made, and some lines break no rule.

# The rule files

## `.claude/skills/dotnet-webapi/SKILL.md`

````markdown
---
name: dotnet-webapi
description: >
  Guides creation and modification of ASP.NET Core Web API endpoints with
  correct HTTP semantics, OpenAPI metadata, and error handling.
  USE FOR: adding new API endpoints (controllers or minimal APIs), wiring up
  OpenAPI/Swagger, creating .http test files, setting up global error handling
  middleware.
  DO NOT USE FOR: general C# coding style, EF Core data access or query
  optimization (use optimizing-ef-core-queries), frontend/Blazor work, gRPC
  services, or SignalR hubs.
license: MIT
---

# ASP.NET Core Web API

Produce well-structured ASP.NET Core Web API endpoints with proper HTTP
semantics, OpenAPI documentation, and error handling.

## When to Use

Use this skill when working on ASP.NET Core HTTP APIs, including:

- adding or modifying Web API endpoints implemented with controllers or minimal APIs;
- wiring up OpenAPI/Swagger metadata and endpoint documentation;
- defining request/response DTOs and consistent HTTP status code behavior;
- adding `.http` files or similar request-based API testing artifacts;
- configuring centralized API error handling middleware or exception mapping.

## When Not to Use

Do not use this skill for:

- general C# coding style or non-API refactoring;
- EF Core data modeling or query optimization work; use `optimizing-ef-core-queries`;
- frontend, Razor, or Blazor UI changes;
- gRPC services;
- SignalR hubs or real-time messaging flows.

## Inputs / prerequisites

Before applying this skill, gather the project context needed to match the
existing API style and wiring:

- the ASP.NET Core entry point, typically `Program.cs`;
- any existing controllers, especially classes inheriting `ControllerBase` or
  using `[ApiController]`;
- any existing minimal API registrations such as `app.MapGet`, `app.MapPost`,
  `app.MapPut`, or `app.MapDelete`;
- related DTO, model, validation, and error-handling types already used by the project;
- available build, run, and test commands so changes can be verified.

If the user asks for a new endpoint, inspect the current project structure first
so the implementation follows the established conventions rather than mixing styles.
## Workflow

### Step 1: Determine the API style

Scan the project for existing endpoint patterns before writing any code.

1. Search for classes inheriting `ControllerBase` or decorated with `[ApiController]`.
2. Search `Program.cs` or endpoint files for `app.MapGet`, `app.MapPost`, etc.
3. If the project already uses **controllers**, continue with controllers.
4. If the project already uses **minimal APIs**, continue with minimal APIs.
5. If neither exists (new project), **default to minimal APIs** unless the user
   explicitly requests controllers.

Do not mix styles in the same project.

### Step 2: Define request and response types

Create dedicated types for API input and output. Never expose EF Core entities
directly in request or response bodies.

**Use `sealed record` for all DTOs.** Records enforce immutability, provide
value-based equality, and produce concise code. Seal them to prevent unintended
inheritance and enable JIT devirtualization (CA1852).

**Naming convention:**

| Role | Convention | Example |
|------|-----------|---------|
| Input (create) | `Create{Entity}Request` | `CreateProductRequest` |
| Input (update) | `Update{Entity}Request` | `UpdateProductRequest` |
| Output (single) | `{Entity}Response` | `ProductResponse` |
| Output (list) | `{Entity}ListResponse` | `ProductListResponse` |

**XML doc comments on all DTOs:** Add `<summary>` XML doc comments to every
request and response type exposed in the API. These comments are automatically
included in the generated OpenAPI specification, producing richer documentation
without extra metadata calls.

Reference: https://learn.microsoft.com/en-us/aspnet/core/fundamentals/openapi/openapi-comments

**Date and time values — use `DateTimeOffset`:** When a DTO includes a date or
time property, always use `DateTimeOffset` instead of `DateTime`.
`DateTimeOffset` preserves the UTC offset, avoids ambiguous timezone
conversions, and serializes to ISO 8601 with offset information in JSON — which
is what API consumers expect.

Reference: https://learn.microsoft.com/en-us/dotnet/api/system.datetimeoffset
**JSON serialization options — preserve existing behavior by default:** For
existing APIs, do **not** introduce stricter serialization/deserialization settings
unless the project already uses them or the user explicitly asks for them. Settings
such as case-sensitive property matching and strict number handling can break
existing clients. For **new projects**, or when strict JSON handling is explicitly
requested, configure options like the following to minimize the potential of
processing malicious requests:

```csharp
// Apply these settings only for new projects, when the existing project already
// uses them, or when the user explicitly requests stricter JSON behavior.
builder.Services.ConfigureHttpJsonOptions(options =>
{
    // disallow reading numbers from JSON strings
    options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
    // match properties with exact casing during deserialization
    options.SerializerOptions.PropertyNameCaseInsensitive = false;
    // reject duplicate JSON property names during deserialization
    options.SerializerOptions.AllowDuplicateProperties = false;
    // omit null properties from serialized output
    options.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
});
```
**Enum properties — serialize as strings by default:** Unless the user
explicitly requests integer serialization, all enum properties should be
serialized as strings. String-serialized enums are human-readable, less fragile
when values are reordered, and produce better OpenAPI documentation. See Step 4
for the `JsonStringEnumConverter` configuration.

**Response DTOs** — use positional sealed records for concise, immutable output:

```csharp
/// <summary>Represents a product returned by the API.</summary>
public sealed record ProductResponse(
    int Id,
    string Name,
    decimal Price,
    Category Category,
    bool IsAvailable,
    DateTimeOffset CreatedAt);
```

**Request DTOs** — use sealed records with `init` properties so data annotations
work naturally:

```csharp
/// <summary>Payload for creating a new product.</summary>
public sealed record CreateProductRequest
{
    [Required, MaxLength(200)]
    public required string Name { get; init; }

    [Range(0.01, 999999.99)]
    public required decimal Price { get; init; }

    public required Category Category { get; init; }
}
```

Follow the same pattern for `Update{Entity}Request` records, adding any
additional properties the update requires (e.g., `IsAvailable`).

**Minimal API validation — register explicitly:** Data-annotation validation
(`[Required]`, `[MaxLength]`, `[Range]`, etc.) is automatic in MVC controllers,
but minimal APIs require explicit opt-in. For **.NET 10+** projects using minimal
APIs, add the validation services in `Program.cs`:

```csharp
builder.Services.AddValidation();
```

This wires up an endpoint filter that validates parameters decorated with data
annotations before the handler executes, returning a `400 Bad Request` with a
validation problem details response on failure.

Reference: https://learn.microsoft.com/aspnet/core/fundamentals/minimal-apis?view=aspnetcore-10.0

**Do not** use mutable classes (`{ get; set; }`) for DTOs. Mutable DTOs allow
accidental modification after construction and lose the self-documenting
immutability that records provide.

### Step 3: Implement the endpoints

Whether using controllers or minimal APIs, follow these HTTP conventions
consistently.

**Organizing minimal API endpoints:** For projects using minimal APIs, organize
endpoints by resource using static classes with a static `Map<Resource>` method.
This pattern keeps endpoint definitions grouped by resource type, making the
code more maintainable and easier to navigate as the API grows.

**Pattern structure:**

1. Create one static class per resource (e.g., `ProductEndpoints`, `CategoryEndpoints`).
2. Define a static `Map<Resource>(this WebApplication app)` extension method.
3. Inside the method, call `MapGet`, `MapPost`, `MapPut`, `MapDelete`, etc. for
   that resource's endpoints.
4. In `Program.cs`, call each resource's `Map` method in order.

**Minimal API return types — prefer `TypedResults`:**

Always prefer `TypedResults` over the `Results` factory. `TypedResults` embeds
response type information in the method signature, giving the OpenAPI generator
richer metadata automatically.

When a handler returns **multiple result types** (e.g., `Ok` or `NotFound`),
annotate the lambda with an explicit `Results<T1, T2>` return type. This
lets you use `TypedResults` while still giving the compiler a common type:

```csharp
async Task<Results<Ok<ProductResponse>, NotFound>> (int id, ...) => ...
```

**Do not** use `TypedResults.Ok(x)` and `TypedResults.NotFound()` in a bare
ternary without an explicit return type annotation. `Ok<T>` and `NotFound` are
different types with no common base the compiler can infer, which causes
`CS1593: Delegate 'RequestDelegate' does not take N arguments` because the
compiler falls back to matching `RequestDelegate(HttpContext)`.

**Fallback — `Results` factory:** If a handler has many conditional branches
(7+ result types), you may use the `Results` factory (`Results.Ok()`,
`Results.NotFound()`) which returns `IResult`, sacrificing compile-time OpenAPI
inference for simpler signatures.

**Status codes:**

| Operation | Success | Common errors |
|-----------|---------|---------------|
| GET (single) | `200 OK` | `404 Not Found` |
| GET (list) | `200 OK` | — |
| POST (create) | `201 Created` with `Location` header | `400 Bad Request`, `409 Conflict` |
| PUT (full update) | `200 OK` | `400 Bad Request`, `404 Not Found` |
| PATCH (partial/action) | `200 OK` | `400 Bad Request`, `404 Not Found` |
| DELETE | `204 No Content` | `404 Not Found`, `409 Conflict` |

**POST 201 responses:** Always return a `Location` header pointing to the
newly created resource.

- Controllers: use `CreatedAtAction(nameof(GetById), new { id = ... }, response)`
- Minimal APIs: use `TypedResults.Created($"/api/products/{id}", response)`

**CancellationToken:** Accept `CancellationToken` in every endpoint signature
and forward it through to all async calls (service methods, EF Core queries,
`HttpClient` calls). This allows the server to stop work when a client
disconnects.

```csharp
// Controller example
[HttpGet("{id}")]
public async Task<ActionResult<ProductResponse>> GetById(
    int id, CancellationToken cancellationToken)
{
    var product = await _productService.GetByIdAsync(id, cancellationToken);
    return product is null ? NotFound() : Ok(product);
}

// Minimal API example — TypedResults with explicit return type (recommended)
app.MapGet("/api/products/{id}", async Task<Results<Ok<ProductResponse>, NotFound>> (
    int id, IProductService service, CancellationToken cancellationToken) =>
{
    var product = await service.GetByIdAsync(id, cancellationToken);
    return product is null ? TypedResults.NotFound() : TypedResults.Ok(product);
});
```

### Step 4: Wire up OpenAPI

Every ASP.NET Core Web API should have OpenAPI documentation. Check whether
the project already has OpenAPI configured before adding it.

**For .NET 9+ projects**, use the built-in ASP.NET Core OpenAPI support
(`builder.Services.AddOpenApi()` + `app.MapOpenApi()` in development).
This is all that is needed — no additional packages required.

**Do NOT add any `Swashbuckle.*` NuGet package** (`Swashbuckle.AspNetCore`,
`Swashbuckle.AspNetCore.SwaggerUI`, `Swashbuckle.AspNetCore.SwaggerGen`,
etc.) to .NET 9+ projects. Swashbuckle has known compatibility issues with
.NET 9+ and .NET 10 OpenAPI types. For projects targeting .NET 8 or earlier,
Swashbuckle is acceptable. If the project already has Swashbuckle installed,
keep it unless the user asks to remove it.

Reference: https://learn.microsoft.com/en-us/aspnet/core/fundamentals/openapi/overview

**OpenAPI metadata on endpoints:** Add descriptive metadata so the generated
documentation is useful, not just a list of routes. For minimal APIs, chain
the metadata methods:

```csharp
app.MapGet("/api/products/{id}", handler)
    .WithName("GetProductById")
    .WithSummary("Get a product by ID")
    .WithDescription("Returns the full product details including category.")
    .Produces<ProductResponse>(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status404NotFound);
```

**Enum serialization (strings by default):** Configure JSON serialization so
enums appear as readable strings in both API responses and OpenAPI schemas.
Always add this configuration unless the user explicitly requests integer
enum serialization. Configure it for both minimal APIs and controllers, as
they use different option types:

```csharp
// Minimal APIs
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// Controllers / MVC
builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });
```

### Step 5: Set up error handling

Use a global exception handler so that individual endpoints do not need
try-catch blocks. Return RFC 7807 Problem Details for all error responses.

**For .NET 8+ projects**, prefer the built-in exception handler middleware:

```csharp
builder.Services.AddProblemDetails();

app.UseExceptionHandler();
app.UseStatusCodePages();
```

If the project needs custom exception-to-status-code mapping (e.g., a
`NotFoundException` should return 404), implement `IExceptionHandler`:

```csharp
internal sealed class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger)
    : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var (statusCode, title) = exception switch
        {
            KeyNotFoundException => (StatusCodes.Status404NotFound, "Not Found"),
            ArgumentException => (StatusCodes.Status400BadRequest, "Bad Request"),
            InvalidOperationException => (StatusCodes.Status409Conflict, "Conflict"),
            _ => (0, (string?)null)
        };

        if (statusCode == 0)
            return false; // Let the default handler deal with it

        // Important: returning true below suppresses the exception diagnostics middleware
        // for this exception, so ensure it is logged/telemetrized before returning.
        logger.LogWarning(exception, "Handled API exception: {Title}", title);

        httpContext.Response.StatusCode = statusCode;
        await httpContext.Response.WriteAsJsonAsync(new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            // Do not use exception.Message here — it may leak sensitive internal details.
            // Use a safe, user-facing message instead.
            Detail = title,
            Instance = httpContext.Request.Path
        }, cancellationToken);

        return true;
    }
}
```

Register it:

```csharp
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddProblemDetails();

app.UseExceptionHandler();
```

**File placement:** Always place exception handler classes in a `Middleware/`
folder to maintain consistent project organization. Do not place them at the
project root.

### Step 6: Use a service layer

Do not inject data stores directly into controllers or endpoint handlers.
Create a service interface and a sealed implementation class that owns the
data access logic and mapping between entities and request/response types.

Always define an interface for every service — this enables unit testing with
mocks and follows the Dependency Inversion Principle:

```csharp
// Services/IProductService.cs
public interface IProductService
{
    Task<IReadOnlyList<ProductResponse>> GetAllAsync(CancellationToken ct);
    Task<ProductResponse?> GetByIdAsync(int id, CancellationToken ct);
    Task<ProductResponse> CreateAsync(CreateProductRequest request, CancellationToken ct);
}

// Services/ProductService.cs
public sealed class ProductService(...) : IProductService
{
    // Data access logic, entity-to-DTO mapping
}
```

Register with the interface, not the concrete type:

```csharp
// In Program.cs
builder.Services.AddScoped<IProductService, ProductService>();
```

For EF Core data access patterns (migrations, Fluent API configuration,
`AsNoTracking`, seed data), see the `optimizing-ef-core-queries` skill.

### Step 7: Create a .http test file

After implementing endpoints, create a `.http` file in the project root that
demonstrates how to call every new endpoint. This serves as living
documentation and a quick manual test harness.

```http
@baseUrl = http://localhost:5000

### Get all products
GET {{baseUrl}}/api/products

### Get product by ID
GET {{baseUrl}}/api/products/1

### Create a product
POST {{baseUrl}}/api/products
Content-Type: application/json

{
  "name": "Wireless Mouse",
  "price": 29.99,
  "category": "Electronics"
}

### Delete a product
DELETE {{baseUrl}}/api/products/1
```

Include at least one request per endpoint with realistic bodies. Show error
paths (e.g., non-existent IDs). Match the port to `launchSettings.json`.

### Step 8: Build and verify

1. Run `dotnet build` — confirm zero errors and zero warnings.
2. Start the app and verify the OpenAPI document loads (default: `/openapi/v1.json`).
3. Run the requests in the `.http` file and confirm correct status codes.

## Validation

- [ ] All endpoints return correct HTTP status codes per the table in Step 3
- [ ] POST endpoints return `201 Created` with a `Location` header
- [ ] DELETE endpoints return `204 No Content`
- [ ] Every endpoint signature includes `CancellationToken`
- [ ] `CancellationToken` is forwarded to all downstream async calls
- [ ] OpenAPI document is generated and includes all new endpoints
- [ ] Endpoints have summary/description metadata for OpenAPI
- [ ] Enum values appear as strings in JSON responses and OpenAPI schemas (unless user explicitly requested integer serialization)
- [ ] Error responses use RFC 7807 Problem Details format
- [ ] Domain entities are not exposed directly in API request/response bodies
- [ ] All API-exposed DTOs have `<summary>` XML doc comments
- [ ] Date and time properties use `DateTimeOffset`, not `DateTime`
- [ ] A `.http` file exists with a request for every new endpoint
- [ ] `dotnet build` passes with zero errors and zero warnings
- [ ] All DTOs are `sealed record` types (not mutable classes)
- [ ] Minimal API handlers use `TypedResults` with explicit `Results<T1, T2>` return types
- [ ] Every service has a corresponding interface registered in DI
- [ ] Exception handlers are placed in the `Middleware/` folder

## Common Pitfalls

| Pitfall | Solution |
|---------|----------|
| Exposing domain entities as API responses | Create separate `sealed record` request/response types. Entities leak navigation properties and internal fields. |
| Forgetting `CancellationToken` | Add to every endpoint and forward through the entire async call chain. |
| Returning `200 OK` from POST create | Return `201 Created` with a `Location` header. |
| Missing OpenAPI metadata | Chain `.WithName()`, `.WithSummary()`, `.WithDescription()`, `.Produces<T>()` on every endpoint. |
| Injecting data stores directly into endpoints | Use a service layer with an interface for separation and testability. |
| Mixing controller and minimal API styles | Pick one per project and be consistent. |
| `TypedResults` in ternary without explicit return type | `Ok<T>` and `NotFound` have no common base — annotate with `Task<Results<Ok<T>, NotFound>>` or fall back to `Results` factory. |
| Using mutable classes for DTOs | Use `sealed record` with positional syntax (responses) or `init` properties (requests). |
| Registering services without interfaces | Define `IService` and register with `AddScoped<IService, Service>()`. |
| Adding any `Swashbuckle.*` package to new .NET 9+ projects | Use built-in `AddOpenApi()` + `MapOpenApi()`. Do not add `Swashbuckle.AspNetCore`, `Swashbuckle.AspNetCore.SwaggerUI`, or any other Swashbuckle package. |
| Missing XML doc comments on DTOs | Add `<summary>` XML doc comments to every request and response type. These flow into the generated OpenAPI spec automatically. |
| Using `DateTime` for date/time properties | Use `DateTimeOffset` instead — it preserves UTC offset, avoids timezone ambiguity, and serializes correctly in JSON. |
| Serializing enums as integers | Configure `JsonStringEnumConverter` so enums serialize as strings by default. Only use integer serialization if the user explicitly requests it. |

## More Info

- [ASP.NET Core Web API overview](https://learn.microsoft.com/en-us/aspnet/core/web-api/) — fundamental concepts for building Web APIs
- [OpenAPI in ASP.NET Core](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/openapi/overview) — built-in OpenAPI support in .NET 9+
- [OpenAPI from XML comments](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/openapi/openapi-comments) — how XML doc comments flow into the OpenAPI spec
- [Minimal APIs overview](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/minimal-apis/overview) — routing, parameter binding, and response types
- [Handle errors in ASP.NET Core APIs](https://learn.microsoft.com/en-us/aspnet/core/web-api/handle-errors) — Problem Details and exception handling
- [DateTimeOffset](https://learn.microsoft.com/en-us/dotnet/api/system.datetimeoffset) — preferred type for date/time values in APIs
````

## `.claude/skills/react-best-practices/SKILL.md`

````markdown
---
name: vercel-react-best-practices
description: React and Next.js performance optimization guidelines from Vercel Engineering. This skill should be used when writing, reviewing, or refactoring React/Next.js code to ensure optimal performance patterns. Triggers on tasks involving React components, Next.js pages, data fetching, bundle optimization, or performance improvements.
license: MIT
metadata:
  author: vercel
  version: "1.0.0"
---

# Vercel React Best Practices

Comprehensive performance optimization guide for React and Next.js applications, maintained by Vercel. Contains 70 rules across 8 categories, prioritized by impact to guide automated refactoring and code generation.

## When to Apply

Reference these guidelines when:
- Writing new React components or Next.js pages
- Implementing data fetching (client or server-side)
- Reviewing code for performance issues
- Refactoring existing React/Next.js code
- Optimizing bundle size or load times

## Rule Categories by Priority

| Priority | Category | Impact | Prefix |
|----------|----------|--------|--------|
| 1 | Eliminating Waterfalls | CRITICAL | `async-` |
| 2 | Bundle Size Optimization | CRITICAL | `bundle-` |
| 3 | Server-Side Performance | HIGH | `server-` |
| 4 | Client-Side Data Fetching | MEDIUM-HIGH | `client-` |
| 5 | Re-render Optimization | MEDIUM | `rerender-` |
| 6 | Rendering Performance | MEDIUM | `rendering-` |
| 7 | JavaScript Performance | LOW-MEDIUM | `js-` |
| 8 | Advanced Patterns | LOW | `advanced-` |

## Quick Reference

### 1. Eliminating Waterfalls (CRITICAL)

- `async-cheap-condition-before-await` - Check cheap sync conditions before awaiting flags or remote values
- `async-defer-await` - Move await into branches where actually used
- `async-parallel` - Use Promise.all() for independent operations
- `async-dependencies` - Use better-all for partial dependencies
- `async-api-routes` - Start promises early, await late in API routes
- `async-suspense-boundaries` - Use Suspense to stream content

### 2. Bundle Size Optimization (CRITICAL)

- `bundle-barrel-imports` - Import directly, avoid barrel files
- `bundle-analyzable-paths` - Prefer statically analyzable import and file-system paths to avoid broad bundles and traces
- `bundle-dynamic-imports` - Use next/dynamic for heavy components
- `bundle-defer-third-party` - Load analytics/logging after hydration
- `bundle-conditional` - Load modules only when feature is activated
- `bundle-preload` - Preload on hover/focus for perceived speed

### 3. Server-Side Performance (HIGH)

- `server-auth-actions` - Authenticate server actions like API routes
- `server-cache-react` - Use React.cache() for per-request deduplication
- `server-cache-lru` - Use LRU cache for cross-request caching
- `server-dedup-props` - Avoid duplicate serialization in RSC props
- `server-hoist-static-io` - Hoist static I/O (fonts, logos) to module level
- `server-no-shared-module-state` - Avoid module-level mutable request state in RSC/SSR
- `server-serialization` - Minimize data passed to client components
- `server-parallel-fetching` - Restructure components to parallelize fetches
- `server-parallel-nested-fetching` - Chain nested fetches per item in Promise.all
- `server-after-nonblocking` - Use after() for non-blocking operations

### 4. Client-Side Data Fetching (MEDIUM-HIGH)

- `client-swr-dedup` - Use SWR for automatic request deduplication
- `client-event-listeners` - Deduplicate global event listeners
- `client-passive-event-listeners` - Use passive listeners for scroll
- `client-localstorage-schema` - Version and minimize localStorage data

### 5. Re-render Optimization (MEDIUM)

- `rerender-defer-reads` - Don't subscribe to state only used in callbacks
- `rerender-memo` - Extract expensive work into memoized components
- `rerender-memo-with-default-value` - Hoist default non-primitive props
- `rerender-dependencies` - Use primitive dependencies in effects
- `rerender-derived-state` - Subscribe to derived booleans, not raw values
- `rerender-derived-state-no-effect` - Derive state during render, not effects
- `rerender-functional-setstate` - Use functional setState for stable callbacks
- `rerender-lazy-state-init` - Pass function to useState for expensive values
- `rerender-simple-expression-in-memo` - Avoid memo for simple primitives
- `rerender-split-combined-hooks` - Split hooks with independent dependencies
- `rerender-move-effect-to-event` - Put interaction logic in event handlers
- `rerender-transitions` - Use startTransition for non-urgent updates
- `rerender-use-deferred-value` - Defer expensive renders to keep input responsive
- `rerender-use-ref-transient-values` - Use refs for transient frequent values
- `rerender-no-inline-components` - Don't define components inside components

### 6. Rendering Performance (MEDIUM)

- `rendering-animate-svg-wrapper` - Animate div wrapper, not SVG element
- `rendering-content-visibility` - Use content-visibility for long lists
- `rendering-hoist-jsx` - Extract static JSX outside components
- `rendering-svg-precision` - Reduce SVG coordinate precision
- `rendering-hydration-no-flicker` - Use inline script for client-only data
- `rendering-hydration-suppress-warning` - Suppress expected mismatches
- `rendering-activity` - Use Activity component for show/hide
- `rendering-conditional-render` - Use ternary, not && for conditionals
- `rendering-usetransition-loading` - Prefer useTransition for loading state
- `rendering-resource-hints` - Use React DOM resource hints for preloading
- `rendering-script-defer-async` - Use defer or async on script tags

### 7. JavaScript Performance (LOW-MEDIUM)

- `js-batch-dom-css` - Group CSS changes via classes or cssText
- `js-index-maps` - Build Map for repeated lookups
- `js-cache-property-access` - Cache object properties in loops
- `js-cache-function-results` - Cache function results in module-level Map
- `js-cache-storage` - Cache localStorage/sessionStorage reads
- `js-combine-iterations` - Combine multiple filter/map into one loop
- `js-length-check-first` - Check array length before expensive comparison
- `js-early-exit` - Return early from functions
- `js-hoist-regexp` - Hoist RegExp creation outside loops
- `js-min-max-loop` - Use loop for min/max instead of sort
- `js-set-map-lookups` - Use Set/Map for O(1) lookups
- `js-tosorted-immutable` - Use toSorted() for immutability
- `js-flatmap-filter` - Use flatMap to map and filter in one pass
- `js-request-idle-callback` - Defer non-critical work to browser idle time

### 8. Advanced Patterns (LOW)

- `advanced-effect-event-deps` - Don't put `useEffectEvent` results in effect deps
- `advanced-event-handler-refs` - Store event handlers in refs
- `advanced-init-once` - Initialize app once per app load
- `advanced-use-latest` - useLatest for stable callback refs

## How to Use

Read individual rule files for detailed explanations and code examples:

```
rules/async-parallel.md
rules/bundle-barrel-imports.md
```

Each rule file contains:
- Brief explanation of why it matters
- Incorrect code example with explanation
- Correct code example with explanation
- Additional context and references

## Full Compiled Document

For the complete guide with all rules expanded: `AGENTS.md`
````

# The findings

## F1

- rule file: `.claude/skills/dotnet-webapi/SKILL.md`
- rule: Return RFC 7807 Problem Details for all error responses.
- at: `src/Sonarr.Http/Middleware/VersionMiddleware.cs:40`
- reason: The new catch block writes a plain-text 500 body instead of an RFC 7807 Problem Details response.

```
      25                  context.Response.OnStarting(() =>
      26                  {
      27                      context.Response.Headers[VERSIONHEADER] = Version;
      28  
      29                      return Task.CompletedTask;
      30                  });
      31              }
      32  
      33              try
      34              {
      35                  await _next(context);
      36              }
      37              catch (System.Exception)
      38              {
      39                  context.Response.StatusCode = 500;
>>    40                  await context.Response.WriteAsync("Internal server error");
      41              }
      42          }
      43      }
      44  }
      45  
```

## F2

- rule file: `.claude/skills/react-best-practices/SKILL.md`
- rule: `rendering-conditional-render` - Use ternary, not && for conditionals
- at: `frontend/src/Settings/Profiles/Quality/QualityProfileItemGroup.tsx:163`
- reason: The change replaces a ternary conditional render with an && conditional render, which the rule says not to use.

```
     148          {mode === 'editSizes' ? (
     149            <label className={styles.editSizesQualityNameLabel}>
     150              <div className={styles.nameContainer}>
     151                <div
     152                  className={classNames(
     153                    styles.name,
     154                    !allowed && styles.notAllowed
     155                  )}
     156                >
     157                  {name}
     158                </div>
     159              </div>
     160            </label>
     161          ) : null}
     162  
>>   163          {mode !== 'editSizes' && (
     164            <div ref={handleRef} className={styles.dragHandle}>
     165              <Icon
     166                className={styles.dragIcon}
     167                name={icons.REORDER}
     168                title={translate('Reorder')}
     169              />
     170            </div>
     171          )}
     172        </div>
     173  
     174        {mode === 'default' ? null : (
     175          <div
     176            className={classNames(
     177              mode === 'editGroups' && styles.items,
     178              mode === 'editGroups' &&
```

## F3

- rule file: `.claude/skills/react-best-practices/SKILL.md`
- rule: Use ternary, not && for conditionals
- at: `frontend/src/Settings/Profiles/Quality/QualityProfileItem.tsx:83`
- reason: The change swaps an existing ternary (`? ... : null`) for a `&&` conditional render, which the rendering-conditional-render rule says to avoid.

```
      68    return (
      69      <div
      70        ref={ref}
      71        className={classNames(
      72          styles.qualityProfileItem,
      73          mode === 'editSizes' && styles.editSizes,
      74          isDragging && styles.isDragging
      75        )}
      76      >
      77        <label
      78          className={classNames(
      79            styles.qualityNameContainer,
      80            mode === 'editSizes' && styles.editSizes
      81          )}
      82        >
>>    83          {mode === 'editGroups' && !groupId && (
      84            <IconButton
      85              className={styles.createGroupButton}
      86              name={icons.GROUP}
      87              title={translate('Group')}
      88              aria-label={translate('Group')}
      89              onPress={handleCreateGroupPress}
      90            />
      91          )}
      92  
      93          {mode === 'default' ? (
      94            <CheckInput
      95              className={styles.checkInput}
      96              containerClassName={styles.checkInputContainer}
      97              name={name}
      98              value={allowed}
```

## F4

- rule file: `.claude/skills/react-best-practices/SKILL.md`
- rule: Use ternary, not && for conditionals
- at: `frontend/src/Settings/Profiles/Quality/QualityProfileItemGroup.tsx:143`
- reason: The change swaps an existing ternary (`? ... : null`) for a `&&` conditional render, which the rendering-conditional-render rule says to avoid.

```
     128                </div>
     129  
     130                <div className={styles.groupQualities}>
     131                  {items.map(({ quality }) => {
     132                    return (
     133                      <Label key={quality.id} outline={true}>
     134                        {quality.name}
     135                      </Label>
     136                    );
     137                  })}
     138                </div>
     139              </div>
     140            </label>
     141          ) : null}
     142  
>>   143          {mode === 'editSizes' && (
     144            <label className={styles.editSizesQualityNameLabel}>
     145              <div className={styles.nameContainer}>
     146                <div
     147                  className={classNames(
     148                    styles.name,
     149                    !allowed && styles.notAllowed
     150                  )}
     151                >
     152                  {name}
     153                </div>
     154              </div>
     155            </label>
     156          )}
     157  
     158          {mode === 'editSizes' ? null : (
```

## F5

- rule file: `.claude/skills/react-best-practices/SKILL.md`
- rule: `rendering-conditional-render` - Use ternary, not && for conditionals
- at: `frontend/src/Settings/General/SecuritySettings.tsx:187`
- reason: The change replaces an existing ternary (`? ... : null`) with a `&&` conditional render, which the rule says to avoid.

```
     172        <FormRow>
     173          <FormLabel>{translate('Authentication')}</FormLabel>
     174          <FormInputHelpText text={translate('AuthenticationMethodHelpText')} />
     175          <FormInputHelpText
     176            text={translate('AuthenticationRequiredWarning')}
     177            isWarning={true}
     178          />
     179          <FormInput
     180            type={inputTypes.SELECT}
     181            name="authenticationMethod"
     182            values={authenticationMethodOptions}
     183            onChange={onInputChange}
     184            {...authenticationMethod}
     185          />
     186        </FormRow>
>>   187        {authenticationEnabled && (
     188          <FormRow>
     189            <FormLabel>{translate('AuthenticationRequired')}</FormLabel>
     190            <FormInputHelpText
     191              text={translate('AuthenticationRequiredHelpText')}
     192            />
     193            <FormInput
     194              type={inputTypes.SELECT}
     195              name="authenticationRequired"
     196              values={authenticationRequiredOptions}
     197              onChange={onInputChange}
     198              {...authenticationRequired}
     199            />
     200          </FormRow>
     201        )}
     202  
```

## F6

- rule file: `.claude/skills/react-best-practices/SKILL.md`
- rule: Use ternary, not && for conditionals
- at: `frontend/src/Components/Form/KeyValueListInputItem.tsx:81`
- reason: The change replaces an existing ternary (`isNew ? null : (...)`) with an `&&` conditional render, which the rendering-conditional-render rule says to avoid.

```
      66        </div>
      67  
      68        <div className={styles.valueInputWrapper}>
      69          <TextInput
      70            className={styles.valueInput}
      71            name="value"
      72            value={value}
      73            placeholder={valuePlaceholder}
      74            onChange={handleValueChange}
      75            onFocus={onFocus}
      76            onBlur={onBlur}
      77          />
      78        </div>
      79  
      80        <div className={styles.buttonWrapper}>
>>    81          {!isNew && (
      82            <IconButton
      83              name={icons.REMOVE}
      84              aria-label={translate('Remove')}
      85              tabIndex={-1}
      86              onPress={handleRemovePress}
      87            />
      88          )}
      89        </div>
      90      </div>
      91    );
      92  }
      93  
      94  export default KeyValueListInputItem;
      95  
```

## F7

- rule file: `.claude/skills/react-best-practices/SKILL.md`
- rule: `rerender-no-inline-components` - Don't define components inside components
- at: `frontend/src/Settings/Quality/Definition/QualityDefinitions.tsx:68`
- reason: SizeNotice is defined as a component inside the QualityDefinitions component body, so it is recreated on every render.

```
      53        isSaving,
      54        hasPendingChanges,
      55      });
      56    }, [hasPendingChanges, isSaving, onChildStateChange]);
      57  
      58    useEffect(() => {
      59      if (wasResettingQualityDefinitions && !isResettingQualityDefinitions) {
      60        queryClient.invalidateQueries({ queryKey: ['/qualitydefinition'] });
      61      }
      62    }, [
      63      isResettingQualityDefinitions,
      64      wasResettingQualityDefinitions,
      65      queryClient,
      66    ]);
      67  
>>    68    const SizeNotice = () => (
      69      <Alert kind={kinds.INFO}>
      70        <InlineMarkdown data={translate('QualityDefinitionsSizeNotice')} />
      71      </Alert>
      72    );
      73  
      74    return (
      75      <FieldSet
      76        legend={translate('QualityDefinitions')}
      77        caption={translate('QualityDefinitionsCaption')}
      78        notice={<SizeNotice />}
      79      >
      80        <PageSectionContent
      81          errorMessage={translate('QualityDefinitionsLoadError')}
      82          isFetching={isFetching}
      83          isPopulated={isFetched}
```

## F8

- rule file: `.claude/skills/react-best-practices/SKILL.md`
- rule: `rendering-conditional-render` - Use ternary, not && for conditionals
- at: `frontend/src/Components/FieldSet.tsx:17`
- reason: The conditional render uses && instead of a ternary, unlike the legend line above.

```
       2  import SectionHeading from './SectionHeading';
       3  import styles from './FieldSet.module.css';
       4  
       5  interface FieldSetProps {
       6    legend?: ReactNode;
       7    caption?: ReactNode;
       8    notice?: ReactNode;
       9    children?: ReactNode;
      10  }
      11  
      12  function FieldSet({ legend, caption, notice, children }: FieldSetProps) {
      13    return (
      14      <div className={styles.section}>
      15        {legend ? <SectionHeading title={legend} description={caption} /> : null}
      16  
>>    17        {notice && <div className={styles.notice}>{notice}</div>}
      18  
      19        <section className={styles.fieldSet}>{children}</section>
      20      </div>
      21    );
      22  }
      23  
      24  export default FieldSet;
      25  
```

## F9

- rule file: `.claude/skills/react-best-practices/SKILL.md`
- rule: `rendering-hoist-jsx` - Extract static JSX outside components
- at: `frontend/src/Components/Link/ClipboardButton.tsx:60`
- reason: The clipboard icon element is fully static but is created inside the component on every render instead of being hoisted to module level.

```
      45      try {
      46        if ('clipboard' in navigator) {
      47          await navigator.clipboard.writeText(value);
      48        } else {
      49          copy(value);
      50        }
      51  
      52        setState('success');
      53      } catch (e) {
      54        setState('error');
      55        console.error(`Failed to copy to clipboard`, e);
      56      }
      57    }, [value]);
      58  
      59    const isError = state === 'error';
>>    60    const clipboardIcon = <Icon name={icons.CLIPBOARD} aria-hidden={true} />;
      61  
      62    const stateIndicator = state && (
      63      <StatusIndicator
      64        className={label ? undefined : styles.stateIconContainer}
      65        label={translate(isError ? 'CopyToClipboardError' : 'CopiedToClipboard')}
      66        role={isError ? 'alert' : 'status'}
      67        aria-atomic={true}
      68      >
      69        <Icon
      70          name={isError ? icons.DANGER : icons.CHECK}
      71          kind={isError ? kinds.DANGER : kinds.SUCCESS}
      72          aria-hidden={true}
      73        />
      74      </StatusIndicator>
      75    ) : null;
```

## F10

- rule file: `.claude/skills/react-best-practices/SKILL.md`
- rule: `rendering-conditional-render` - Use ternary, not && for conditionals
- at: `frontend/src/Components/Link/ClipboardButton.tsx:62`
- reason: The conditional rendering of the state indicator uses && instead of a ternary.

```
      47          await navigator.clipboard.writeText(value);
      48        } else {
      49          copy(value);
      50        }
      51  
      52        setState('success');
      53      } catch (e) {
      54        setState('error');
      55        console.error(`Failed to copy to clipboard`, e);
      56      }
      57    }, [value]);
      58  
      59    const isError = state === 'error';
      60    const clipboardIcon = <Icon name={icons.CLIPBOARD} aria-hidden={true} />;
      61  
>>    62    const stateIndicator = state && (
      63      <StatusIndicator
      64        className={label ? undefined : styles.stateIconContainer}
      65        label={translate(isError ? 'CopyToClipboardError' : 'CopiedToClipboard')}
      66        role={isError ? 'alert' : 'status'}
      67        aria-atomic={true}
      68      >
      69        <Icon
      70          name={isError ? icons.DANGER : icons.CHECK}
      71          kind={isError ? kinds.DANGER : kinds.SUCCESS}
      72          aria-hidden={true}
      73        />
      74      </StatusIndicator>
      75    ) : null;
      76  
      77    return (
```

## F11

- rule file: `.claude/skills/react-best-practices/SKILL.md`
- rule: Derive state during render, not effects
- at: `frontend/src/Components/Tooltip/Tooltip.tsx:62`
- reason: isTooltipOpen is derived from isOpen and isDisabled, but the change stores it in state and syncs it through an effect instead of computing it during render.

```
      47      className,
      48      bodyClassName = styles.body,
      49      anchor,
      50      tooltip,
      51      contentRole = 'tooltip',
      52      isAnchorFocusable = true,
      53      isDisabled = false,
      54      kind = kinds.DEFAULT,
      55      position,
      56      canFlip = true,
      57    } = props;
      58  
      59    const [isOpen, setIsOpen] = useState(false);
      60    const [isTooltipOpen, setIsTooltipOpen] = useState(false);
      61  
>>    62    React.useEffect(() => {
      63      setIsTooltipOpen(isOpen && !isDisabled);
      64    }, [isOpen, isDisabled]);
      65  
      66    const arrowRef = useRef(null);
      67  
      68    const { refs, context, floatingStyles } = useFloating({
      69      middleware: [
      70        offset({ mainAxis: 10 }),
      71        flip({
      72          crossAxis: canFlip ? 'alignment' : false,
      73          mainAxis: canFlip,
      74          fallbackAxisSideDirection: 'start',
      75          padding: VIEWPORT_PADDING,
      76        }),
      77        shift({ padding: VIEWPORT_PADDING }),
```

# Output schema

```json
{
  "$schema": "http://json-schema.org/draft-07/schema#",
  "title": "Bar 3 judge output (benchmark only, D558)",
  "type": "object",
  "required": ["verdicts"],
  "additionalProperties": false,
  "properties": {
    "verdicts": {
      "type": "array",
      "items": {
        "type": "object",
        "required": ["finding", "verdict", "why"],
        "additionalProperties": false,
        "properties": {
          "finding": { "type": "string", "pattern": "^F[0-9]+$" },
          "verdict": { "type": "boolean" },
          "why": { "type": "string", "minLength": 1 }
        }
      }
    }
  }
}
```
