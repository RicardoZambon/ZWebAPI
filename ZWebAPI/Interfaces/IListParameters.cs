namespace ZWebAPI.Interfaces
{
    /// <summary>
    /// Interface for list parameters.
    /// </summary>
    public interface IListParameters : ISummaryParameters
    {
        /// <summary>
        /// Gets or sets the end row.
        /// </summary>
        /// <value>
        /// The end row.
        /// </value>
        int EndRow { get; set; }

        /// <summary>
        /// Gets or sets the sort.
        /// </summary>
        /// <value>
        /// The sort.
        /// </value>
        IDictionary<string, string> Sort { get; set; }

        /// <summary>
        /// Gets or sets the quick search text. Each word must appear in at least one property of the
        /// list model marked with <see cref="Attributes.QuickSearchAttribute"/>.
        /// </summary>
        /// <value>
        /// The search text, or <c>null</c> for no search.
        /// </value>
        /// <remarks>
        /// The default implementation has no search, so a class that implements this interface
        /// without the property still compiles and behaves as before.
        /// </remarks>
        string? Search { get => null; set { } }

        /// <summary>
        /// Gets or sets the start row.
        /// </summary>
        /// <value>
        /// The start row.
        /// </value>
        int StartRow { get; set; }
    }
}