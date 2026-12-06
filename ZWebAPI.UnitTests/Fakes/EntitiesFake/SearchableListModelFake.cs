using ZWebAPI.Attributes;

namespace ZWebAPI.UnitTests.Fakes.EntitiesFake
{
    /// <summary>
    /// List model with quick-search properties, used when projecting <see cref="EntityFake"/> rows.
    /// </summary>
    internal class SearchableListModelFake
    {
        /// <summary>Gets or sets the identifier.</summary>
        public long ID { get; set; }

        /// <summary>Gets or sets the name. Searched.</summary>
        [QuickSearch]
        public string? Name { get; set; }

        /// <summary>Gets or sets the child's name, flattened as a mapper would. Searched.</summary>
        [QuickSearch]
        public string? ChildName { get; set; }

        /// <summary>Gets or sets the age. Marked, but not text, so never searched.</summary>
        [QuickSearch]
        public int Age { get; set; }

        /// <summary>Gets or sets a code that is shown but not searched.</summary>
        public string? Code { get; set; }

        /// <summary>Gets or sets a note the projection never sets.</summary>
        public string? Note { get; set; }

        /// <summary>Gets a label computed in code, which a database cannot order by.</summary>
        public string Label => $"{Name} ({ID})";
    }
}
