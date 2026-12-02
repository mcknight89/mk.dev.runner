using System.Globalization;
using System.Windows.Data;

namespace mk.dev.runner.desktop.Controls
{
    public sealed class CardColumns : IValueConverter
    {
        private const double MinCardWidth = 340;

        public object Convert(object value, Type t, object p, CultureInfo c)
        {
            var min = p is string s && double.TryParse(s, CultureInfo.InvariantCulture, out var given) ? given : MinCardWidth;
            return value is double width ? Math.Max(1, (int)(width / min)) : 1;
        }

        public object ConvertBack(object value, Type t, object p, CultureInfo c)
        {
            throw new NotSupportedException();
        }
    }
}
