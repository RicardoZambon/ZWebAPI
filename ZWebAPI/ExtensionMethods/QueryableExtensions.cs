// Ignore Spelling: Queryable

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;
using ZWebAPI.Attributes;
using ZWebAPI.Enums;
using ZWebAPI.Interfaces;
using ZWebAPI.Models;
using ZWebAPI.Models.Catalog;

namespace ZWebAPI.ExtensionMethods
{
    /// <summary>
    /// Extension methods for <see cref="System.Linq.IQueryable{T}"/>.
    /// </summary>
    public static class QueryableExtensions
    {
        #region Public methods
        /// <summary>
        /// Gets the catalog result model fom a query.
        /// </summary>
        /// <typeparam name="TEntity">The type of the entity.</typeparam>
        /// <typeparam name="TKey">The type of the key.</typeparam>
        /// <param name="query">The query.</param>
        /// <param name="parameters">The parameters.</param>
        /// <param name="valueSelector">The value selector.</param>
        /// <param name="displaySelector">The display selector.</param>
        /// <param name="customFilter">The custom filter.</param>
        /// <returns>The catalog result model.</returns>
        public static CatalogResultModel<TKey> GetCatalog<TEntity, TKey>(this IQueryable<TEntity> query, ICatalogParameters parameters, Expression<Func<TEntity, TKey>> valueSelector, Expression<Func<TEntity, string?>> displaySelector, Expression<Func<CatalogEntryModel<TKey>, bool>>? customFilter = null)
            where TEntity : class
            where TKey : struct
        {
            // Builds the SELECT query dynamically.
            ParameterExpression parameter = Expression.Parameter(typeof(TEntity), "x");

            InvocationExpression valueExpression = Expression.Invoke(valueSelector, parameter);
            InvocationExpression displayExpression = Expression.Invoke(displaySelector, parameter);

            NewExpression newExpression = Expression.New(typeof(CatalogEntryModel<TKey>));
            List<MemberBinding> bindings = new() {
                Expression.Bind(typeof(CatalogEntryModel<TKey>).GetProperty(nameof(CatalogEntryModel<TKey>.Value))!, valueExpression),
                Expression.Bind(typeof(CatalogEntryModel<TKey>).GetProperty(nameof(CatalogEntryModel<TKey>.Display))!, displayExpression),
            };

            MemberInitExpression memberInit = Expression.MemberInit(newExpression, bindings);

            Expression<Func<TEntity, CatalogEntryModel<TKey>>> lambda = Expression.Lambda<Func<TEntity, CatalogEntryModel<TKey>>>(memberInit, parameter);

            // Execute the query.
            IQueryable<CatalogEntryModel<TKey>> catalogQuery = query.Select(lambda);
            bool hasCriteria = false;

            // When needed, apply criteria.
            if (!string.IsNullOrWhiteSpace(parameters.Criteria))
            {
                hasCriteria = true;
                if (customFilter is not null)
                {
                    catalogQuery = catalogQuery
                        .Where(customFilter);
                }
                else
                {
                    catalogQuery = catalogQuery
                        .Where(x => x.Display != null && EF.Functions.Like(x.Display.ToLower(), $"%{parameters.Criteria.ToLower()}%"));
                }
            }

            // Build the result class.
            CatalogResultModel<TKey> result = new();

            if (parameters.MaxResults > 0 && catalogQuery.Count() > parameters.MaxResults)
            {
                if (!hasCriteria)
                {
                    result.ShouldUseCriteria = true;
                }
                else
                {
                    catalogQuery = catalogQuery.Take(parameters.MaxResults);
                }
            }

            if (!result.ShouldUseCriteria)
            {
                result.Entries = catalogQuery.OrderBy(x => x.Display);
            }

            return result;
        }

        /// <summary>
        /// Sorts a query by the fields in <see cref="IListParameters.Sort"/>.
        /// </summary>
        /// <remarks>
        /// Each key names a public property of <typeparamref name="TEntity"/> (case-insensitive) and
        /// each value is <c>asc</c> or <c>desc</c>; anything other than <c>desc</c>/<c>descending</c>
        /// sorts ascending. Keys apply in the order sent. Only simple values the query can order by
        /// count: a property with a setter that the projection sets, when the query ends in one. Any
        /// other field is ignored, so the client cannot reach anything outside the list model or make
        /// the query fail. When at least one field applies, the <c>ID</c> property, when it counts too,
        /// is added last so pages stay stable. With no field that applies, the caller's order is kept
        /// and made stable: see <see cref="EnsureStableOrder{TEntity}(IQueryable{TEntity})"/>.
        /// </remarks>
        /// <typeparam name="TEntity">The type of the entity.</typeparam>
        /// <param name="query">The query.</param>
        /// <param name="parameters">The parameters.</param>
        /// <returns>The sorted query.</returns>
        public static IQueryable<TEntity> ApplySort<TEntity>(this IQueryable<TEntity> query, IListParameters parameters)
        {
            ArgumentNullException.ThrowIfNull(query);

            if (parameters?.Sort is not { Count: > 0 } sort)
            {
                return query.EnsureStableOrder();
            }

            IOrderedQueryable<TEntity>? ordered = null;
            HashSet<string> sortedProperties = new(StringComparer.Ordinal);
            HashSet<string>? projected = GetProjectedMembers(query.Expression, typeof(TEntity));

            foreach (KeyValuePair<string, string> field in sort)
            {
                PropertyInfo? property = FindSortableProperty<TEntity>(field.Key, projected);
                if (property is null || !sortedProperties.Add(property.Name))
                {
                    continue;
                }

                ordered = OrderByProperty(ordered ?? query, property, IsDescending(field.Value), thenBy: ordered is not null);
            }

            if (ordered is null)
            {
                // Every field was unknown: the same as no sort.
                return query.EnsureStableOrder();
            }

            PropertyInfo? key = FindSortableProperty<TEntity>("ID", projected);
            if (key is not null && sortedProperties.Add(key.Name))
            {
                ordered = OrderByProperty(ordered, key, descending: false, thenBy: true);
            }

            return ordered;
        }

        /// <summary>
        /// Makes the order of a query stable for paging, by its <c>ID</c> property.
        /// </summary>
        /// <remarks>
        /// A query that ends in an order gets <c>ThenBy(ID)</c>, unless it already orders by <c>ID</c>.
        /// A query with no order anywhere gets <c>OrderBy(ID)</c>; without it the database may return
        /// a page's rows in any order, so rows could repeat or go missing between pages. A query
        /// ordered before a later step, such as a projection, is left as it is: apply this before
        /// that step. Nothing changes when the query has no <c>ID</c> it can order by.
        /// </remarks>
        /// <typeparam name="TEntity">The type of the entity.</typeparam>
        /// <param name="query">The query.</param>
        /// <returns>The query, in a stable order where possible.</returns>
        public static IQueryable<TEntity> EnsureStableOrder<TEntity>(this IQueryable<TEntity> query)
        {
            ArgumentNullException.ThrowIfNull(query);

            PropertyInfo? key = FindSortableProperty<TEntity>("ID", GetProjectedMembers(query.Expression, typeof(TEntity)));
            if (key is null)
            {
                return query;
            }

            if (IsOrderingCall(query.Expression))
            {
                return OrdersBy(query.Expression, key.Name) ? query : OrderByProperty(query, key, descending: false, thenBy: true);
            }

            return HasOrdering(query.Expression) ? query : OrderByProperty(query, key, descending: false, thenBy: false);
        }

        /// <summary>
        /// Filters a query by the quick search text in <see cref="IListParameters.Search"/>.
        /// </summary>
        /// <remarks>
        /// The text is split into words on white space; only the first <see cref="ListSearch.MaxWords"/>
        /// count. Each word must appear in at least one <see cref="string"/> property of
        /// <typeparamref name="TEntity"/> marked with <see cref="QuickSearchAttribute"/>. The match is a
        /// <c>LIKE '%word%'</c> with the wildcards in the word escaped, so <c>50%</c> means the text
        /// itself, and the pattern is sent as a parameter. Case and accents follow the column's
        /// collation, or <see cref="ListSearch.Collation"/> when set. A query that is not run by
        /// Entity Framework, such as a list in memory, matches with a case-insensitive
        /// <see cref="string.Contains(string, StringComparison)"/> instead. With no text, or no marked
        /// property, the query is returned as it is.
        /// </remarks>
        /// <typeparam name="TEntity">The type of the entity, usually the list model.</typeparam>
        /// <param name="query">The query.</param>
        /// <param name="parameters">The parameters.</param>
        /// <returns>The filtered query.</returns>
        public static IQueryable<TEntity> ApplySearch<TEntity>(this IQueryable<TEntity> query, IListParameters parameters)
        {
            ArgumentNullException.ThrowIfNull(query);

            string[] words = SplitSearch(parameters?.Search);
            PropertyInfo[] properties = GetQuickSearchProperties(typeof(TEntity));
            if (words.Length == 0 || properties.Length == 0)
            {
                return query;
            }

            bool runByEntityFramework = query.Provider is IAsyncQueryProvider;
            ParameterExpression parameter = Expression.Parameter(typeof(TEntity), "x");
            Expression? allWords = null;

            foreach (string word in words)
            {
                // Read from an object, as a captured variable is, so the database gets a parameter and
                // reuses one plan for every search instead of compiling one per text.
                Expression pattern = Expression.Property(
                    Expression.Constant(new SearchPattern(runByEntityFramework ? $"%{EscapeLike(word)}%" : word)),
                    nameof(SearchPattern.Value));
                Expression? anyProperty = null;

                foreach (PropertyInfo property in properties)
                {
                    MemberExpression value = Expression.Property(parameter, property);
                    Expression found;
                    if (runByEntityFramework)
                    {
                        Expression compared = ListSearch.Collation is { Length: > 0 } collation
                            ? Expression.Call(CollateMethod, Expression.Constant(EF.Functions), value, Expression.Constant(collation))
                            : value;
                        found = Expression.Call(LikeWithEscapeMethod, Expression.Constant(EF.Functions), compared, pattern, Expression.Constant(LikeEscape));
                    }
                    else
                    {
                        found = Expression.Call(value, ContainsIgnoringCaseMethod, pattern, Expression.Constant(StringComparison.OrdinalIgnoreCase));
                    }

                    Expression match = Expression.AndAlso(Expression.NotEqual(value, Expression.Constant(null, typeof(string))), found);
                    anyProperty = anyProperty is null ? match : Expression.OrElse(anyProperty, match);
                }

                allWords = allWords is null ? anyProperty : Expression.AndAlso(allWords, anyProperty!);
            }

            return query.Where(Expression.Lambda<Func<TEntity, bool>>(allWords!, parameter));
        }

        /// <summary>
        /// Get a range from a query, capped at <see cref="ListPaging.MaxPageSize"/> rows.
        /// </summary>
        /// <typeparam name="TEntity">The type of the entity.</typeparam>
        /// <param name="query">The query.</param>
        /// <param name="parameters">The parameters. <see cref="IListParameters.EndRow"/> is the number of rows to take; zero or less means the cap.</param>
        /// <returns>Return the range results.</returns>
        public static IQueryable<TEntity> GetRange<TEntity>(this IQueryable<TEntity> query, IListParameters parameters)
        {
            return query.GetRange(parameters, ListPaging.MaxPageSize);
        }

        /// <summary>
        /// Get a range from a query, capped at <paramref name="maxPageSize"/> rows.
        /// </summary>
        /// <typeparam name="TEntity">The type of the entity.</typeparam>
        /// <param name="query">The query.</param>
        /// <param name="parameters">The parameters. <see cref="IListParameters.EndRow"/> is the number of rows to take; zero or less means the cap.</param>
        /// <param name="maxPageSize">The most rows to return.</param>
        /// <returns>Return the range results.</returns>
        /// <exception cref="ArgumentOutOfRangeException">When <paramref name="maxPageSize"/> is zero or less.</exception>
        public static IQueryable<TEntity> GetRange<TEntity>(this IQueryable<TEntity> query, IListParameters parameters, int maxPageSize)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxPageSize);

            if (parameters?.StartRow > 0)
            {
                query = query.Skip(parameters.StartRow);
            }

            int requested = parameters?.EndRow ?? 0;

            return query.Take(requested > 0 ? Math.Min(requested, maxPageSize) : maxPageSize);
        }

        /// <summary>
        /// Tries to filter the query.
        /// </summary>
        /// <typeparam name="TEntity">The type of the entity.</typeparam>
        /// <typeparam name="TValue">The type of the value.</typeparam>
        /// <param name="query">The query.</param>
        /// <param name="parameters">The parameters.</param>
        /// <param name="selector">The selector.</param>
        /// <param name="filterType">Type of the filter.</param>
        /// <returns>Return the query filtered.</returns>
        public static IQueryable<TEntity> TryFilter<TEntity, TValue>(this IQueryable<TEntity> query, ISummaryParameters parameters, Expression<Func<TEntity, TValue>> selector, FilterTypes filterType)
        {
            MemberExpression? memberExpression = GetMemberExpression(selector);
            if (memberExpression is null)
            {
                return query;
            }

            string parameterName = GetParameterName(memberExpression);
            if (!parameters.HasFilter(parameterName))
            {
                return query;
            }

            object? filterValue = parameters.GetFilterValue(parameterName, typeof(TValue));

            return RunFilter(query, selector.Parameters.First(), memberExpression, filterValue, filterType);
        }

        /// <summary>
        /// Tries the filter.
        /// </summary>
        /// <typeparam name="TEntity">The type of the entity.</typeparam>
        /// <typeparam name="TValue">The type of the value.</typeparam>
        /// <param name="query">The query.</param>
        /// <param name="parameters">The parameters.</param>
        /// <param name="selector">The selector.</param>
        /// <param name="parameterName">Name of the parameter.</param>
        /// <param name="filterType">Type of the filter.</param>
        /// <returns>Return the query filtered.</returns>
        public static IQueryable<TEntity> TryFilter<TEntity, TValue>(this IQueryable<TEntity> query, ISummaryParameters parameters, Expression<Func<TEntity, TValue>> selector, string parameterName, FilterTypes filterType)
        {
            if (!parameters.HasFilter(parameterName))
            {
                return query;
            }

            MemberExpression? memberExpression = GetMemberExpression(selector);
            if (memberExpression is null)
            {
                return query;
            }

            object? filterValue = parameters.GetFilterValue(parameterName, typeof(TValue));

            return RunFilter(query, selector.Parameters.First(), memberExpression, filterValue, filterType);
        }

        /// <summary>
        /// Tries to filter the query with arbitrary value.
        /// </summary>
        /// <typeparam name="TEntity">The type of the entity.</typeparam>
        /// <typeparam name="TValue">The type of the value.</typeparam>
        /// <param name="query">The query.</param>
        /// <param name="selector">The selector.</param>
        /// <param name="filterValue">The filter value.</param>
        /// <param name="filterType">Type of the filter.</param>
        /// <returns>Return the query filtered.</returns>
        public static IQueryable<TEntity> TryFilterWithValue<TEntity, TValue>(this IQueryable<TEntity> query, Expression<Func<TEntity, TValue>> selector, object? filterValue, FilterTypes filterType)
        {
            MemberExpression? memberExpression = GetMemberExpression(selector);

            if (memberExpression is null)
            {
                return query;
            }

            return RunFilter(query, selector.Parameters.First(), memberExpression, filterValue, filterType);
        }
        #endregion

        #region Private methods
        private const string LikeEscape = "\\";

        private static readonly ConcurrentDictionary<Type, PropertyInfo[]> QuickSearchProperties = new();

        private static readonly MethodInfo LikeWithEscapeMethod = typeof(DbFunctionsExtensions).GetMethod(
            nameof(DbFunctionsExtensions.Like),
            [typeof(DbFunctions), typeof(string), typeof(string), typeof(string)])!;

        private static readonly MethodInfo CollateMethod = typeof(RelationalDbFunctionsExtensions)
            .GetMethod(nameof(RelationalDbFunctionsExtensions.Collate))!
            .MakeGenericMethod(typeof(string));

        private static readonly MethodInfo ContainsIgnoringCaseMethod = typeof(string).GetMethod(
            nameof(string.Contains),
            [typeof(string), typeof(StringComparison)])!;

        /// <summary>
        /// The members of <paramref name="type"/> the query can order by. <c>null</c> means every
        /// member: the query reads the entity, or a list in memory, as it is. Otherwise it is the
        /// members a projection into <paramref name="type"/> sets by name. When the query cannot be
        /// read, such as a projection through a constructor, the set is empty: sorting is refused
        /// rather than risking a query the database cannot translate. Steps that keep the row type,
        /// such as filters, orders, paging, <c>Distinct</c> or <c>AsNoTracking</c>, are looked through.
        /// </summary>
        private static HashSet<string>? GetProjectedMembers(Expression expression, Type type)
        {
            Expression current = expression;
            while (current is MethodCallExpression call && call.Arguments.Count > 0 && IsQuerySource(call.Arguments[0]))
            {
                // The step that builds the list model: a Select, or the result selector of a Join,
                // GroupJoin or SelectMany, as C# query syntax writes a join. Either way it is the
                // last argument, and a lambda that returns the list model.
                if (call.Method.DeclaringType == typeof(Queryable)
                    && call.Method.Name is nameof(Queryable.Select) or nameof(Queryable.Join)
                        or nameof(Queryable.GroupJoin) or nameof(Queryable.SelectMany)
                    && call.Arguments[^1] is UnaryExpression { Operand: LambdaExpression lambda }
                    && lambda.ReturnType == type)
                {
                    return lambda.Body is MemberInitExpression init
                        ? init.Bindings.Select(binding => binding.Member.Name).ToHashSet(StringComparer.Ordinal)
                        : [];
                }

                if (ElementTypeOf(call.Type) != type || ElementTypeOf(call.Arguments[0].Type) != type)
                {
                    // A step that changes the row type in a way not read here.
                    return [];
                }

                current = call.Arguments[0];
            }

            // The query's own source: an entity set, or a list in memory, of this very type.
            return ElementTypeOf(current.Type) == type ? null : [];
        }

        private static bool IsQuerySource(Expression expression)
        {
            return ElementTypeOf(expression.Type) is not null;
        }

        private static Type? ElementTypeOf(Type type)
        {
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IQueryable<>))
            {
                return type.GetGenericArguments()[0];
            }

            return type.GetInterfaces()
                .FirstOrDefault(face => face.IsGenericType && face.GetGenericTypeDefinition() == typeof(IQueryable<>))
                ?.GetGenericArguments()[0];
        }

        /// <summary>
        /// Whether the outer query orders its rows at any of its own steps, before or after a
        /// projection. Orders inside a filter or a projection, such as a subquery, do not count.
        /// </summary>
        private static bool HasOrdering(Expression expression)
        {
            Expression current = expression;
            while (current is MethodCallExpression call && call.Arguments.Count > 0 && IsQuerySource(call.Arguments[0]))
            {
                if (IsOrderingCall(call))
                {
                    return true;
                }

                current = call.Arguments[0];
            }

            return false;
        }

        private static string EscapeLike(string word)
        {
            return word
                .Replace(LikeEscape, LikeEscape + LikeEscape, StringComparison.Ordinal)
                .Replace("%", LikeEscape + "%", StringComparison.Ordinal)
                .Replace("_", LikeEscape + "_", StringComparison.Ordinal)
                .Replace("[", LikeEscape + "[", StringComparison.Ordinal);
        }

        private static PropertyInfo[] GetQuickSearchProperties(Type type)
        {
            return QuickSearchProperties.GetOrAdd(type, static t => t
                .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(property => property.PropertyType == typeof(string)
                    && property.CanRead
                    && property.GetIndexParameters().Length == 0
                    && property.IsDefined(typeof(QuickSearchAttribute), inherit: true))
                .ToArray());
        }

        private static string[] SplitSearch(string? search)
        {
            if (string.IsNullOrWhiteSpace(search))
            {
                return [];
            }

            return search
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(ListSearch.MaxWords)
                .ToArray();
        }

        private static bool IsOrderingCall(Expression? expression)
        {
            return expression is MethodCallExpression { Method.DeclaringType: Type declaring } call
                && declaring == typeof(Queryable)
                && call.Method.Name is nameof(Queryable.OrderBy) or nameof(Queryable.OrderByDescending)
                    or nameof(Queryable.ThenBy) or nameof(Queryable.ThenByDescending);
        }

        private static bool OrdersBy(Expression expression, string propertyName)
        {
            // Walks the chain of OrderBy/ThenBy calls, looking for one that already sorts by the key.
            Expression current = expression;
            while (IsOrderingCall(current))
            {
                MethodCallExpression step = (MethodCallExpression)current;
                if (step.Arguments[1] is UnaryExpression { Operand: LambdaExpression { Body: MemberExpression member } }
                    && member.Expression is ParameterExpression
                    && member.Member.Name == propertyName)
                {
                    return true;
                }

                current = step.Arguments[0];
            }

            return false;
        }

        private static Expression<Func<TEntity, bool>>? BuildLambda<TEntity>(Expression body, ParameterExpression parameter)
            => Expression.Lambda<Func<TEntity, bool>>(body, parameter);

        private static MemberExpression? GetMemberExpression<TEntity, TValue>(Expression<Func<TEntity, TValue>> selector)
        {
            MemberExpression? memberExpression = null;

            if (selector.Body is MemberExpression selectorMemberExpression)
            {
                memberExpression = selectorMemberExpression;
            }
            else if (selector.Body is UnaryExpression selectorUnaryExpression && selectorUnaryExpression.Operand is MemberExpression)
            {
                memberExpression = (MemberExpression)selectorUnaryExpression.Operand;
            }

            return memberExpression;
        }

        private static string GetParameterName(MemberExpression? memberExpression)
        {
            Stack<string> members = new();
            while (memberExpression != null)
            {
                members.Push(memberExpression.Member.Name);
                memberExpression = memberExpression.Expression as MemberExpression;
            }
            return string.Join(string.Empty, members);
        }

        private static IQueryable<TEntity> RunFilter<TEntity>(this IQueryable<TEntity> query, ParameterExpression parameter, MemberExpression memberExpression, object? filterValue, FilterTypes filterType)
        {
            if (filterType == FilterTypes.Like)
            {
                filterValue = $"%{filterValue}%";
            }

            UnaryExpression value = Expression.Convert(Expression.Constant(filterValue), memberExpression.Type);

            Expression<Func<TEntity, bool>>? where = null;
            switch (filterType)
            {
                case FilterTypes.Like:
                    if (typeof(DbFunctionsExtensions).GetMethods().FirstOrDefault(x => x.Name == "Like" && x.GetParameters().Length == 3) is MethodInfo method)
                    {
                        where = BuildLambda<TEntity>(Expression.Call(method, Expression.Constant(EF.Functions), memberExpression, value), parameter);
                    }
                    break;
                case FilterTypes.Equals:
                    where = BuildLambda<TEntity>(Expression.Equal(memberExpression, value), parameter);
                    break;
                case FilterTypes.LessThan:
                    where = BuildLambda<TEntity>(Expression.LessThan(memberExpression, value), parameter);
                    break;
                case FilterTypes.LessThanOrEqual:
                    where = BuildLambda<TEntity>(Expression.LessThanOrEqual(memberExpression, value), parameter);
                    break;
                case FilterTypes.GreaterThan:
                    where = BuildLambda<TEntity>(Expression.GreaterThan(memberExpression, value), parameter);
                    break;
                case FilterTypes.GreatherThanOrEqual:
                    where = BuildLambda<TEntity>(Expression.GreaterThanOrEqual(memberExpression, value), parameter);
                    break;
            }

            if (where is not null)
            {
                return query.Where(where);
            }

            return query;
        }

        private static PropertyInfo? FindSortableProperty<TEntity>(string name, HashSet<string>? projected)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return null;
            }

            PropertyInfo? property;
            try
            {
                property = typeof(TEntity).GetProperty(name.Trim(), BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
            }
            catch (AmbiguousMatchException)
            {
                // Two properties differ only by case; refuse rather than guess.
                return null;
            }

            // A property without a setter is computed in code, and one the projection does not set has
            // no value in the query: the database cannot order by either.
            if (property is null || !property.CanRead || !property.CanWrite || property.GetIndexParameters().Length > 0
                || (projected is not null && !projected.Contains(property.Name)))
            {
                return null;
            }

            return IsSortableType(property.PropertyType) ? property : null;
        }

        private static bool IsDescending(string? direction)
        {
            return string.Equals(direction?.Trim(), "desc", StringComparison.OrdinalIgnoreCase)
                || string.Equals(direction?.Trim(), "descending", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsSortableType(Type type)
        {
            Type underlying = Nullable.GetUnderlyingType(type) ?? type;

            return underlying.IsPrimitive
                || underlying.IsEnum
                || underlying == typeof(string)
                || underlying == typeof(decimal)
                || underlying == typeof(DateTime)
                || underlying == typeof(DateTimeOffset)
                || underlying == typeof(DateOnly)
                || underlying == typeof(TimeOnly)
                || underlying == typeof(TimeSpan)
                || underlying == typeof(Guid);
        }

        private static IOrderedQueryable<TEntity> OrderByProperty<TEntity>(IQueryable<TEntity> query, PropertyInfo property, bool descending, bool thenBy)
        {
            ParameterExpression parameter = Expression.Parameter(typeof(TEntity), "x");
            LambdaExpression keySelector = Expression.Lambda(Expression.Property(parameter, property), parameter);

            string methodName = (thenBy, descending) switch
            {
                (false, false) => nameof(Queryable.OrderBy),
                (false, true) => nameof(Queryable.OrderByDescending),
                (true, false) => nameof(Queryable.ThenBy),
                (true, true) => nameof(Queryable.ThenByDescending),
            };

            MethodCallExpression call = Expression.Call(
                typeof(Queryable),
                methodName,
                [typeof(TEntity), property.PropertyType],
                query.Expression,
                Expression.Quote(keySelector));

            return (IOrderedQueryable<TEntity>)query.Provider.CreateQuery<TEntity>(call);
        }
        #endregion

        #region Nested types
        /// <summary>
        /// Holds a search pattern so the query reads it as a member, which Entity Framework sends as
        /// a parameter, rather than as a constant it would write into the SQL.
        /// </summary>
        private sealed class SearchPattern(string value)
        {
            public string Value { get; } = value;
        }
        #endregion
    }
}