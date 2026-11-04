using System.Globalization;

namespace Islet.Core.Tools;

/// <summary>
/// TLS-13: a safe calculator. A small recursive-descent parser over numbers, + − × ÷ * / ^,
/// postfix % (per cent), parentheses, pi and e, and sqrt, sin, cos, tan, asin, acos, atan, ln,
/// log, abs, round, floor, ceil. Nothing is ever compiled or evaluated as code.
/// </summary>
public static class Calculator
{
    public static bool TryEvaluate(string? text, out double result, out string? error)
    {
        result = 0;
        error = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            error = "Nothing to calculate";
            return false;
        }

        try
        {
            var parser = new Parser(text.Replace('×', '*').Replace('÷', '/').Replace('−', '-').Replace(",", string.Empty, StringComparison.Ordinal));
            result = parser.Parse();
            if (double.IsNaN(result) || double.IsInfinity(result))
            {
                error = "That doesn't have a number for an answer";
                return false;
            }

            return true;
        }
        catch (FormatException ex)
        {
            error = ex.Message;
            return false;
        }
    }

    /// <summary>Looks like a sum, not words: digits and at least one operator or function.</summary>
    public static bool LooksLikeMath(string text) =>
        !string.IsNullOrWhiteSpace(text) && text.Any(char.IsDigit) && (text.IndexOfAny(['+', '-', '*', '/', '^', '%', '(', '×', '÷', '−']) >= 0 || text.Contains("sqrt", StringComparison.OrdinalIgnoreCase));

    /// <summary>Up to 12 significant digits, no trailing zeros, invariant ("1234.5", "0.333333333333").</summary>
    public static string Format(double value)
    {
        if (Math.Abs(value) < 1e-12)
        {
            return "0";
        }

        return Math.Abs(value) >= 1e15 || Math.Abs(value) < 1e-6
            ? value.ToString("0.###########E+0", CultureInfo.InvariantCulture)
            : Math.Round(value, Math.Max(0, 11 - (int)Math.Floor(Math.Log10(Math.Abs(value))))).ToString("0.############", CultureInfo.InvariantCulture);
    }

    private sealed class Parser(string text)
    {
        private int _at;

        public double Parse()
        {
            var value = Sum();
            Skip();
            if (_at < text.Length)
            {
                throw new FormatException($"Didn't understand \"{text[_at..]}\"");
            }

            return value;
        }

        private double Sum()
        {
            var value = Product();
            while (true)
            {
                if (Take('+'))
                {
                    value += Product();
                }
                else if (Take('-'))
                {
                    value -= Product();
                }
                else
                {
                    return value;
                }
            }
        }

        private double Product()
        {
            var value = Unary();
            while (true)
            {
                if (Take('*'))
                {
                    value *= Unary();
                }
                else if (Take('/'))
                {
                    var divisor = Unary();
                    value = divisor == 0 ? throw new FormatException("Can't divide by zero") : value / divisor;
                }
                else if (Peek() is '(' || (char.IsLetter(Peek()) && Peek() is not 'e' && !Ahead("e")))
                {
                    value *= Unary(); // "2(3+4)", "2pi"
                }
                else
                {
                    return value;
                }
            }
        }

        // A sign binds looser than ^: -2^2 = -(2^2) = -4, as calculators read it.
        private double Unary()
        {
            if (Take('-'))
            {
                return -Unary();
            }

            return Take('+') ? Unary() : Power();
        }

        // Right-associative: 2^3^2 = 2^9; the exponent may carry a sign (2^-1).
        private double Power()
        {
            var value = Postfix();
            return Take('^') ? Math.Pow(value, Unary()) : value;
        }

        private double Postfix()
        {
            var value = Atom();
            while (Take('%'))
            {
                value /= 100;
            }

            return value;
        }

        private double Atom()
        {
            Skip();
            if (Take('('))
            {
                var inner = Sum();
                return Take(')') ? inner : throw new FormatException("A bracket isn't closed");
            }

            if (_at < text.Length && (char.IsDigit(text[_at]) || text[_at] == '.'))
            {
                var start = _at;
                while (_at < text.Length && (char.IsDigit(text[_at]) || text[_at] == '.'))
                {
                    _at++;
                }

                return double.TryParse(text[start.._at], NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : throw new FormatException($"\"{text[start.._at]}\" isn't a number");
            }

            if (_at < text.Length && char.IsLetter(text[_at]))
            {
                var start = _at;
                while (_at < text.Length && char.IsLetter(text[_at]))
                {
                    _at++;
                }

                var name = text[start.._at].ToLowerInvariant();
                switch (name)
                {
                    case "pi" or "π":
                        return Math.PI;
                    case "e":
                        return Math.E;
                }

                Func<double, double>? function = name switch
                {
                    "sqrt" => Math.Sqrt,
                    "sin" => x => Math.Sin(x),
                    "cos" => x => Math.Cos(x),
                    "tan" => x => Math.Tan(x),
                    "asin" => Math.Asin,
                    "acos" => Math.Acos,
                    "atan" => Math.Atan,
                    "ln" => Math.Log,
                    "log" => Math.Log10,
                    "abs" => Math.Abs,
                    "round" => x => Math.Round(x, MidpointRounding.AwayFromZero),
                    "floor" => Math.Floor,
                    "ceil" => Math.Ceiling,
                    _ => null,
                };
                return function is null ? throw new FormatException($"Don't know \"{name}\"") : function(Unary());
            }

            throw new FormatException(_at < text.Length ? $"Didn't expect \"{text[_at]}\"" : "Something is missing at the end");
        }

        private bool Take(char c)
        {
            Skip();
            if (_at < text.Length && text[_at] == c)
            {
                _at++;
                return true;
            }

            return false;
        }

        private char Peek()
        {
            Skip();
            return _at < text.Length ? text[_at] : '\0';
        }

        private bool Ahead(string word) => string.Compare(text, _at, word, 0, word.Length, StringComparison.OrdinalIgnoreCase) == 0
            && (_at + word.Length >= text.Length || !char.IsLetter(text[_at + word.Length]));

        private void Skip()
        {
            while (_at < text.Length && char.IsWhiteSpace(text[_at]))
            {
                _at++;
            }
        }
    }
}
