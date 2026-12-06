namespace ZWebAPI.Models
{
    /// <summary>
    /// Settings for the quick search of list queries, shared by every list query.
    /// </summary>
    public static class ListSearch
    {
        #region Constants
        /// <summary>
        /// The default for <see cref="MaxWords"/>.
        /// </summary>
        public const int DefaultMaxWords = 8;
        #endregion

        #region Variables
        private static int maxWords = DefaultMaxWords;
        #endregion

        #region Properties
        /// <summary>
        /// Gets or sets the database collation the quick search compares with, such as
        /// <c>Latin1_General_CI_AI</c> on SQL Server to ignore both case and accents. <c>null</c>, the
        /// default, keeps the column's own collation. The database must know the collation; the
        /// in-memory provider supports none. It applies to every list query in the application. Set it
        /// once at startup.
        /// </summary>
        public static string? Collation { get; set; }

        /// <summary>
        /// Gets or sets the most words of a search that count. Words after these are ignored, which
        /// keeps a long text from building a large query. Set it once at startup.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">When set to zero or less.</exception>
        public static int MaxWords
        {
            get => maxWords;
            set
            {
                ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
                maxWords = value;
            }
        }
        #endregion
    }
}
