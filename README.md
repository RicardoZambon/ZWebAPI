# ZWebAPI
ZWebAPI is a library that brings additional functionalities for web API projects.

## Supported frameworks

ZWebAPI ships assets for .NET 8, .NET 9 and .NET 10.

| Target framework | Notes |
| --- | --- |
| `net10.0` | LTS, supported until November 2028 |
| `net9.0` | STS, out of support since May 2026 |
| `net8.0` | LTS, out of support after November 2026 |

ZWebAPI depends on [ZDatabase](https://github.com/RicardoZambon/ZDatabase) and
[ZSecurity](https://github.com/RicardoZambon/ZSecurity), which ship the same three targets.
ZDatabase carries the EF Core dependency for each of them.

The `net9.0` and `net8.0` targets exist for compatibility with applications that have not yet
moved to .NET 10. Both of those runtimes are at or near end of support, so new projects should
target `net10.0`.

## Global exception handling

`AddGlobalExceptionHandling` turns any exception that leaves a controller into an RFC 7807 response,
so actions no longer need a `try/catch` each. It needs ASP.NET Core, which ZWebAPI references
through the `Microsoft.AspNetCore.App` shared framework.

```csharp
builder.Services.AddGlobalExceptionHandling(options =>
{
    // Application-specific mappings. They run after the defaults, so they can override them.
    options.Map<ValidationFailureException>((exception, _) =>
        ExceptionResponse.Content(StatusCodes.Status400BadRequest, exception.Message));
});

WebApplication app = builder.Build();
app.UseGlobalExceptionHandling(); // first in the pipeline
```

Default mappings:

| Exception | Response |
| --- | --- |
| `EntityNotFoundException<T>` | 404 problem |
| `EntityValidationFailureException<TKey>` | 400 validation problem, with the entity key in `entityKey` |
| `MissingUserPermissionException` | 403 problem |
| anything else | 500 problem |

A mapping matches the exact type first, then an open generic, then each base type.

Every problem carries `traceId`. When the response is a fault (500 and above, or a mapping that
calls `Capture()`), the exception goes to the `IExceptionReporter` registered by the application
(it lives in `ZDatabase.Services.Interfaces`, so a core library can implement it without ZWebAPI),
and the identifier it returns is written as `errorId`. Register the reporter as scoped. Without one,
nothing is reported.

The exception detail (message, inner message, stack trace, type) is written only when the host runs
in Development **and** `IsExceptionDetailIncludedInDevelopment` is `true`. It is off by default.

`ActionArgumentsBreadcrumbFilter` is registered with the handler. When an action throws, it adds the
action's arguments as a breadcrumb, so the reported error still says what the action received.

## Health checks

```csharp
builder.Services.AddDefaultHealthChecks();
// ...
app.MapDefaultHealthChecks(); // "/health" and "/health/ready"
```

- `/health` is the liveness probe. It runs no check, so a database outage does not restart the
  process.
- `/health/ready` is the readiness probe. It runs the checks tagged `ready`, which by default is the
  database check: `CanConnectAsync` on the registered `IDbContext`.

## Lists and audit history

ZWebAPI does not depend on a mapping library. Where it turns entities into list models, the
application passes the projection:

```csharp
// Filters run on the entity. The projection turns it into list models, then sort and paging run on them.
ListResult<UserListModel> result = await query.ToListResultAsync(parameters,
    q => q.Select(x => new UserListModel { ID = x.ID, Name = x.Name }));
```

Paging, sort and search come from the list parameters:

- `StartRow` is how many rows to skip. `EndRow` is how many rows to take.
- A page never has more than `ListPaging.MaxPageSize` rows, 1000 by default. A request with no
  `EndRow` gets that many. Change it once at startup if needed.
- `Sort` maps a list model field to `asc` or `desc`, for example `{ "name": "desc" }`. Fields apply
  in the order sent. A field counts only when the database can order by it: a property with a
  setter that the projection sets by name. Any other field is ignored. Ties are broken by `ID`,
  so pages stay stable.
- The projection may be a `Select`, or the result of a `Join`, `GroupJoin` or `SelectMany`, as C#
  query syntax with a `join` writes it, as long as it sets the list model's members by name.
- A join in the projection must keep one row per source row, so use a left join. With no search,
  `totalRows` counts the source rows, so an inner join that drops rows makes the count too high.
- A list whose projection cannot be read is neither sorted nor given a stable order: one that
  builds the list model through a constructor, or with `OfType` or `Cast`. The client's sort is
  ignored. Order the source by `ID` in the service, before the projection, to keep its pages
  stable.
- With no `Sort`, the order the service set before the projection stays, and `ID` breaks its
  ties. A list the service did not order comes back ordered by `ID`, unless its projection cannot
  be read; see above.
- `Search` is the quick search text. Each word must appear in at least one list model property
  marked with `[QuickSearch]`. It runs before the count, so `totalRows` counts only the matches.
  Wildcards in the text are matched as written: `50%` finds "50%".
- Exports apply the same search and sort but are not paged. They stop at their own row cap instead.

Mark the list model properties the quick search looks in. Only text properties count:

```csharp
public class UserListModel
{
    public long ID { get; set; }

    [QuickSearch]
    public string? Name { get; set; }

    [QuickSearch]
    public string? Email { get; set; }
}
```

Case and accents follow the database column's collation. To ignore both on SQL Server, whatever
the columns use, set the collation once at startup. It applies to every list in the application,
so set it only when every database the application searches knows that collation:

```csharp
ListSearch.Collation = "Latin1_General_CI_AI";
```

A request with a search:

```json
{ "startRow": 0, "endRow": 100, "filters": { "isActive": true }, "sort": { "name": "asc" }, "search": "ana silva" }
```

The projection is a `Func<IQueryable<TSrc>, IQueryable<TDest>>`, so a hand-written `Select` or a
source-generated projection method both fit.

The audit service projects its own list models. It only needs to know how to read a user's name,
because ZWebAPI does not know the application's user type:

```csharp
builder.Services.AddAuditService<ServicesHistory, OperationsHistory, User, long>(user => user.Name);
```
