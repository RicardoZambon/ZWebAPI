using Microsoft.EntityFrameworkCore;
using ZWebAPI.Exporters;
using ZWebAPI.ExtensionMethods;
using ZWebAPI.Interfaces;
using ZWebAPI.Models;
using ZWebAPI.UnitTests.Factories;
using ZWebAPI.UnitTests.Fakes;
using ZWebAPI.UnitTests.Fakes.EntitiesFake;

namespace ZWebAPI.UnitTests.ExtensionMethods
{
    /// <summary>
    /// Tests for the quick search of list queries and the tie-breaker of an unsorted list.
    /// </summary>
    public class QueryableSearchExtensionsTests
    {
        /// <summary>
        /// Test the ApplySearch should keep every row when no text is sent.
        /// </summary>
        /// <param name="search">The search text.</param>
        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void ApplySearch_Pass_KeepsEveryRowWithoutText(string? search)
        {
            // Arrange
            using DbContextFake context = Seed();

            // Act
            IQueryable<SearchableListModelFake> result = Searchable(context).ApplySearch(Parameters(search));

            // Assert
            result.Select(x => x.ID).Should().BeEquivalentTo(new long[] { 1, 2, 3, 4 });
        }

        /// <summary>
        /// Test the ApplySearch should match a word anywhere in any marked property.
        /// </summary>
        /// <param name="search">The search text.</param>
        /// <param name="expected">The IDs expected.</param>
        [Theory]
        [InlineData("lph", new long[] { 1 })]
        [InlineData("Delta", new long[] { 2 })]
        [InlineData("off", new long[] { 3, 4 })]
        public void ApplySearch_Pass_MatchesAnyMarkedProperty(string search, long[] expected)
        {
            // Arrange
            using DbContextFake context = Seed();

            // Act
            IQueryable<SearchableListModelFake> result = Searchable(context).ApplySearch(Parameters(search));

            // Assert
            result.Select(x => x.ID).Should().BeEquivalentTo(expected);
        }

        /// <summary>
        /// Test the ApplySearch should need every word to match, each in any marked property.
        /// </summary>
        /// <param name="search">The search text.</param>
        /// <param name="expected">The IDs expected.</param>
        [Theory]
        [InlineData("Alpha Gamma", new long[] { 1 })]
        [InlineData("  Gamma   Alpha ", new long[] { 1 })]
        [InlineData("Alpha Delta", new long[0])]
        public void ApplySearch_Pass_NeedsEveryWord(string search, long[] expected)
        {
            // Arrange
            using DbContextFake context = Seed();

            // Act
            IQueryable<SearchableListModelFake> result = Searchable(context).ApplySearch(Parameters(search));

            // Assert
            result.Select(x => x.ID).Should().BeEquivalentTo(expected);
        }

        /// <summary>
        /// Test the ApplySearch should read LIKE wildcards in the text as the characters themselves.
        /// </summary>
        /// <param name="search">The search text.</param>
        /// <param name="expected">The IDs expected.</param>
        [Theory]
        [InlineData("50%", new long[] { 3 })]
        [InlineData("5_0", new long[0])]
        [InlineData("[x]", new long[] { 4 })]
        public void ApplySearch_Pass_EscapesWildcards(string search, long[] expected)
        {
            // Arrange
            using DbContextFake context = Seed();

            // Act
            IQueryable<SearchableListModelFake> result = Searchable(context).ApplySearch(Parameters(search));

            // Assert
            result.Select(x => x.ID).Should().BeEquivalentTo(expected);
        }

        /// <summary>
        /// Test the ApplySearch should not search a property without the attribute.
        /// </summary>
        [Fact]
        public void ApplySearch_Pass_IgnoresUnmarkedProperties()
        {
            // Arrange
            using DbContextFake context = Seed();

            // Act
            IQueryable<SearchableListModelFake> result = Searchable(context).ApplySearch(Parameters("CODE-2"));

            // Assert
            result.Should().BeEmpty();
        }

        /// <summary>
        /// Test the ApplySearch should return the query itself when the model has no marked property.
        /// </summary>
        [Fact]
        public void ApplySearch_Pass_ReturnsTheQueryWithoutMarkedProperties()
        {
            // Arrange
            using DbContextFake context = Seed();
            IQueryable<EntityFake> query = context.Entities;

            // Act
            IQueryable<EntityFake> result = query.ApplySearch(Parameters("Alpha"));

            // Assert
            result.Should().BeSameAs(query);
        }

        /// <summary>
        /// Test the ApplySearch should count only the first <see cref="ListSearch.MaxWords"/> words.
        /// </summary>
        [Fact]
        public void ApplySearch_Pass_StopsAtTheWordLimit()
        {
            // Arrange
            using DbContextFake context = Seed();
            int previous = ListSearch.MaxWords;
            ListSearch.MaxWords = 1;

            try
            {
                // Act
                IQueryable<SearchableListModelFake> result = Searchable(context).ApplySearch(Parameters("Alpha Delta"));

                // Assert
                result.Select(x => x.ID).Should().BeEquivalentTo(new long[] { 1 });
            }
            finally
            {
                ListSearch.MaxWords = previous;
            }
        }

        /// <summary>
        /// Test the ApplySearch should compare with <see cref="ListSearch.Collation"/> when one is set.
        /// The in-memory provider cannot run a collation, so the test reads the query it builds.
        /// </summary>
        [Fact]
        public void ApplySearch_Pass_UsesTheConfiguredCollation()
        {
            // Arrange
            using DbContextFake context = Seed();
            string? previous = ListSearch.Collation;
            ListSearch.Collation = "Latin1_General_CI_AI";

            try
            {
                // Act
                IQueryable<SearchableListModelFake> result = Searchable(context).ApplySearch(Parameters("joao"));

                // Assert
                result.Expression.ToString().Should().Contain("Collate").And.Contain("Latin1_General_CI_AI");
            }
            finally
            {
                ListSearch.Collation = previous;
            }
        }

        /// <summary>
        /// Test the MaxWords should refuse zero or less.
        /// </summary>
        [Fact]
        public void MaxWords_Fail_RefusesZero()
        {
            // Act
            Action act = () => ListSearch.MaxWords = 0;

            // Assert
            act.Should().Throw<ArgumentOutOfRangeException>();
        }

        /// <summary>
        /// Test the ToListResultAsync should count only the rows the search matches.
        /// </summary>
        /// <returns>A task.</returns>
        [Fact]
        public async Task ToListResultAsync_Pass_CountsOnlyTheMatches()
        {
            // Arrange
            using DbContextFake context = Seed();
            IListParameters parameters = Parameters("off");
            parameters.EndRow = 1;

            // Act
            ListResult<SearchableListModelFake> result = await context.Entities.ToListResultAsync(parameters, ProjectionFakeFactory.ToSearchableListModel);

            // Assert
            result.TotalRows.Should().Be(2);
            result.Items.Should().ContainSingle();
        }

        /// <summary>
        /// Test the ToListResultAsync should count every row when no text is sent.
        /// </summary>
        /// <returns>A task.</returns>
        [Fact]
        public async Task ToListResultAsync_Pass_CountsEveryRowWithoutText()
        {
            // Arrange
            using DbContextFake context = Seed();

            // Act
            ListResult<SearchableListModelFake> result = await context.Entities.ToListResultAsync(Parameters(null), ProjectionFakeFactory.ToSearchableListModel);

            // Assert
            result.TotalRows.Should().Be(4);
        }

        /// <summary>
        /// Test the ApplySort should break the ties of the caller's order by ID when the client sends no sort.
        /// </summary>
        [Fact]
        public void ApplySort_Pass_BreaksTiesOfTheCallersOrderByID()
        {
            // Arrange
            using DbContextFake context = Seed();
            IQueryable<EntityFake> query = context.Entities.OrderByDescending(x => x.ParentID);

            // Act
            IQueryable<EntityFake> result = query.ApplySort(new ListParametersModel());

            // Assert
            result.Expression.ToString().Should().Contain("ThenBy(x => x.ID)");
            result.Select(x => x.ID).Should().Equal(2, 3, 4, 1);
        }

        /// <summary>
        /// Test the ApplySort should leave the caller's order as it is when it already sorts by ID.
        /// </summary>
        [Fact]
        public void ApplySort_Pass_KeepsAnOrderThatAlreadySortsByID()
        {
            // Arrange
            using DbContextFake context = Seed();
            IQueryable<EntityFake> query = context.Entities.OrderBy(x => x.ParentID).ThenByDescending(x => x.ID);

            // Act
            IQueryable<EntityFake> result = query.ApplySort(new ListParametersModel());

            // Assert
            result.Should().BeSameAs(query);
        }

        /// <summary>
        /// Test the ApplySort should order an unordered query by ID when the client sends no sort.
        /// </summary>
        [Fact]
        public void ApplySort_Pass_OrdersAnUnorderedQueryByID()
        {
            // Arrange
            using DbContextFake context = Seed();
            IQueryable<EntityFake> query = context.Entities.Where(x => x.Age > 0);

            // Act
            IQueryable<EntityFake> result = query.ApplySort(new ListParametersModel());

            // Assert
            result.Expression.ToString().Should().Contain("OrderBy(x => x.ID)");
        }

        /// <summary>
        /// Test the ApplySort should keep the order of a query ordered before its projection.
        /// </summary>
        [Fact]
        public void ApplySort_Pass_KeepsAnOrderSetBeforeTheProjection()
        {
            // Arrange
            using DbContextFake context = Seed();
            IQueryable<SearchableListModelFake> query = ProjectionFakeFactory.ToSearchableListModel(context.Entities.OrderByDescending(x => x.Age));

            // Act
            IQueryable<SearchableListModelFake> result = query.ApplySort(new ListParametersModel());

            // Assert
            result.Should().BeSameAs(query);
        }

        /// <summary>
        /// Test the ApplySort should ignore a property the database cannot order by: one computed in
        /// code, or one the projection does not set.
        /// </summary>
        /// <param name="field">The field the client sends.</param>
        /// <param name="property">The property it names.</param>
        [Theory]
        [InlineData("label", "Label")]
        [InlineData("note", "Note")]
        public void ApplySort_Pass_IgnoresFieldsTheQueryCannotOrderBy(string field, string property)
        {
            // Arrange
            using DbContextFake context = Seed();
            ListParametersModel parameters = new();
            parameters.Sort[field] = "asc";

            // Act
            IQueryable<SearchableListModelFake> result = Searchable(context).ApplySort(parameters);

            // Assert
            result.Expression.ToString().Should().NotContain($"x => x.{property})");
            result.Select(x => x.ID).Should().HaveCount(4);
        }

        /// <summary>
        /// Test the ApplySort should not order by ID when the projection does not set it.
        /// </summary>
        [Fact]
        public void ApplySort_Pass_SkipsAnIDTheProjectionDoesNotSet()
        {
            // Arrange
            using DbContextFake context = Seed();
            IQueryable<SearchableListModelFake> query = context.Entities.Select(x => new SearchableListModelFake { Name = x.Name });
            ListParametersModel parameters = new();
            parameters.Sort["name"] = "asc";

            // Act
            IQueryable<SearchableListModelFake> result = query.ApplySort(parameters);

            // Assert
            result.Expression.ToString().Should().Contain("OrderBy(x => x.Name)").And.NotContain("x.ID");
            result.Select(x => x.Name).Should().Equal("50% off", "500 off [x]", "Alpha", "Beta");
        }

        /// <summary>
        /// Test the ApplySort should refuse to sort a query it cannot read, rather than build one the
        /// database may not translate: a projection through a constructor.
        /// </summary>
        [Fact]
        public void ApplySort_Pass_RefusesAProjectionThroughAConstructor()
        {
            // Arrange
            using DbContextFake context = Seed();
            IQueryable<RecordListModelFake> query = context.Entities.Select(x => new RecordListModelFake(x.ID, x.Name));
            ListParametersModel parameters = new();
            parameters.Sort["name"] = "asc";

            // Act
            IQueryable<RecordListModelFake> sorted = query.ApplySort(parameters);
            IQueryable<RecordListModelFake> unsorted = query.ApplySort(new ListParametersModel());

            // Assert
            sorted.Should().BeSameAs(query);
            unsorted.Should().BeSameAs(query);
        }

        /// <summary>
        /// Test the ApplySort should read the members a join's result sets, as C# query syntax with a
        /// join builds it, and sort by them.
        /// </summary>
        [Fact]
        public void ApplySort_Pass_SortsAListBuiltWithAJoin()
        {
            // Arrange
            using DbContextFake context = Seed();
            IQueryable<SearchableListModelFake> query =
                from entity in context.Entities
                join child in context.Children on entity.ChildID equals child.ID
                select new SearchableListModelFake { ID = entity.ID, Name = entity.Name, ChildName = child.Name };
            ListParametersModel parameters = new();
            parameters.Sort["childName"] = "desc";

            // Act
            IQueryable<SearchableListModelFake> result = query.ApplySort(parameters);

            // Assert
            result.Select(x => x.ChildName).Should().Equal("Gamma", "Delta");
            result.Expression.ToString().Should().Contain("ThenBy(x => x.ID)");
        }

        /// <summary>
        /// Test the ApplySort should still refuse a join whose result is built through a constructor.
        /// </summary>
        [Fact]
        public void ApplySort_Pass_RefusesAJoinBuiltThroughAConstructor()
        {
            // Arrange
            using DbContextFake context = Seed();
            IQueryable<RecordListModelFake> query =
                from entity in context.Entities
                join child in context.Children on entity.ChildID equals child.ID
                select new RecordListModelFake(entity.ID, child.Name);
            ListParametersModel parameters = new();
            parameters.Sort["name"] = "asc";

            // Act
            IQueryable<RecordListModelFake> result = query.ApplySort(parameters);

            // Assert
            result.Should().BeSameAs(query);
        }

        /// <summary>
        /// Test the ApplySort should look through steps that keep the row type, such as Distinct or
        /// TagWith, and still refuse an ID the projection does not set.
        /// </summary>
        [Fact]
        public void ApplySort_Pass_LooksThroughStepsThatKeepTheRowType()
        {
            // Arrange
            using DbContextFake context = Seed();
            IQueryable<SearchableListModelFake> query = context.Entities
                .Select(x => new SearchableListModelFake { Name = x.Name })
                .Distinct()
                .TagWith("list");
            ListParametersModel parameters = new();
            parameters.Sort["name"] = "desc";

            // Act
            IQueryable<SearchableListModelFake> sorted = query.ApplySort(parameters);
            IQueryable<SearchableListModelFake> unsorted = query.ApplySort(new ListParametersModel());

            // Assert
            sorted.Expression.ToString().Should().Contain("OrderByDescending(x => x.Name)").And.NotContain("x.ID");
            unsorted.Should().BeSameAs(query);
        }

        /// <summary>
        /// Test the ApplySort should not take an order inside a filter for the outer query's order.
        /// </summary>
        [Fact]
        public void ApplySort_Pass_IgnoresAnOrderInsideAFilter()
        {
            // Arrange
            using DbContextFake context = Seed();
            IQueryable<EntityFake> query = context.Entities.Where(x => context.Entities.OrderBy(y => y.Age).Select(y => y.ID).Contains(x.ID));

            // Act
            IQueryable<EntityFake> result = query.ApplySort(new ListParametersModel());

            // Assert
            result.Expression.ToString().Should().EndWith("OrderBy(x => x.ID)");
        }

        /// <summary>
        /// Test the ToListResultAsync of a projected query should break the ties of the service's
        /// order by ID during a search too.
        /// </summary>
        /// <returns>A task.</returns>
        [Fact]
        public async Task ToListResultAsync_Pass_BreaksTiesDuringASearchWithoutAProjection()
        {
            // Arrange
            using DbContextFake context = Seed();
            IQueryable<SearchableListModelFake> query = Searchable(context).OrderByDescending(x => x.Age > 15);

            // Act
            ListResult<SearchableListModelFake> result = await query.ToListResultAsync(Parameters("off"));

            // Assert
            result.Items.Select(x => x.ID).Should().Equal(3, 4);
        }

        /// <summary>
        /// Test the ApplySearch should send the pattern as a parameter, not as text in the query.
        /// </summary>
        [Fact]
        public void ApplySearch_Pass_SendsThePatternAsAParameter()
        {
            // Arrange
            using DbContextFake context = Seed();

            // Act
            IQueryable<SearchableListModelFake> result = Searchable(context).ApplySearch(Parameters("Alpha"));

            // Assert
            result.Expression.ToString().Should().NotContain("%Alpha%");
            result.Select(x => x.ID).Should().Equal(1);
        }

        /// <summary>
        /// Test the ApplySearch should match a list in memory, ignoring case.
        /// </summary>
        [Fact]
        public void ApplySearch_Pass_MatchesAListInMemory()
        {
            // Arrange
            IQueryable<SearchableListModelFake> query = new List<SearchableListModelFake>
            {
                new() { ID = 1, Name = "Alpha", ChildName = "Gamma" },
                new() { ID = 2, Name = "Beta" },
                new() { ID = 3, Name = null, ChildName = "50% off" },
            }.AsQueryable();

            // Act
            IQueryable<SearchableListModelFake> result = query.ApplySearch(Parameters("GAMMA alp"));
            IQueryable<SearchableListModelFake> literal = query.ApplySearch(Parameters("50%"));

            // Assert
            result.Select(x => x.ID).Should().Equal(1);
            literal.Select(x => x.ID).Should().Equal(3);
        }

        /// <summary>
        /// Test the ToListResultAsync should break the ties of the service's order by ID, before the projection.
        /// </summary>
        /// <returns>A task.</returns>
        [Fact]
        public async Task ToListResultAsync_Pass_BreaksTiesOfTheServicesOrderBeforeTheProjection()
        {
            // Arrange
            using DbContextFake context = Seed();
            IQueryable<EntityFake> query = context.Entities.OrderByDescending(x => x.ParentID);

            // Act
            ListResult<SearchableListModelFake> result = await query.ToListResultAsync(new ListParametersModel(), ProjectionFakeFactory.ToSearchableListModel);

            // Assert
            result.Items.Select(x => x.ID).Should().Equal(2, 3, 4, 1);
        }

        private static ListParametersModel Parameters(string? search)
        {
            return new ListParametersModel { Search = search };
        }

        private static IQueryable<SearchableListModelFake> Searchable(DbContextFake context)
        {
            return ProjectionFakeFactory.ToSearchableListModel(context.Entities);
        }

        private static DbContextFake Seed()
        {
            DbContextFake context = DbContextFakeFactory.Create();

            context.Entities.AddRange(
                new EntityFake { ID = 1, Name = "Alpha", Age = 10, ParentID = null, Child = new ChildFake { ID = 11, Name = "Gamma" } },
                new EntityFake { ID = 2, Name = "Beta", Age = 20, ParentID = 5, Child = new ChildFake { ID = 12, Name = "Delta" } },
                new EntityFake { ID = 3, Name = "50% off", Age = 30, ParentID = 5 },
                new EntityFake { ID = 4, Name = "500 off [x]", Age = 40, ParentID = 5 });
            context.SaveChanges();

            return context;
        }
    }
}
