using ZWebAPI.UnitTests.Fakes.EntitiesFake;

namespace ZWebAPI.UnitTests.Factories
{
    /// <summary>
    /// Builds the projections used by the list extension tests.
    /// </summary>
    internal static class ProjectionFakeFactory
    {
        /// <summary>
        /// Projects the entities into their list model.
        /// </summary>
        /// <param name="query">The entity query.</param>
        /// <returns>The projected query.</returns>
        internal static IQueryable<EntityListModelFake> ToEntityListModel(IQueryable<EntityFake> query)
        {
            return query.Select(x => new EntityListModelFake { ID = x.ID, Name = x.Name });
        }

        /// <summary>
        /// Projects the entities into a list model with quick-search properties, flattening the child's
        /// name as a mapper would.
        /// </summary>
        /// <param name="query">The entity query.</param>
        /// <returns>The projected query.</returns>
        internal static IQueryable<SearchableListModelFake> ToSearchableListModel(IQueryable<EntityFake> query)
        {
            return query.Select(x => new SearchableListModelFake
            {
                ID = x.ID,
                Name = x.Name,
                ChildName = x.Child != null ? x.Child.Name : null,
                Age = x.Age,
                Code = "CODE-" + x.ID,
            });
        }
    }
}
