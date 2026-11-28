namespace SaS1Explorer.CSConsole.Lexers
{
    public abstract class Lexer
    {
        public virtual IEnumerable<char> Delimiters => Enumerable.Empty<char>();

        protected abstract Microsoft.Xna.Framework.Color HighlightColor { get; }

        public string ColorTag => colorTag ?? (colorTag = BuildColorTag(HighlightColor));

        private static string BuildColorTag(Microsoft.Xna.Framework.Color c)
        {
            // Convert byte fields to hex RRGGBB
            string hex = c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");
            return "<color=#" + hex + ">";
        }
        private string colorTag;

        public abstract bool TryMatchCurrent(LexerBuilder lexer);
    }
}
