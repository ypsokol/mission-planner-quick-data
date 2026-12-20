// Minimal NUnit 3 compatible subset + console runner, used only for offline builds
// (-p:UseNUnitShim=true). Not shipped. Supports exactly what the tests use.
#pragma warning disable CA1019, CA1813, CA1031, CA1303, CA1305, CA1062, CA1822, CA1000, CA1716, CA1720, CA1810, CA2201, CA1307, CA1310, CA1852, CA1305, CA1311, CA1304
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;

namespace NUnit.Framework
{
    [AttributeUsage(AttributeTargets.Class)] public class TestFixtureAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Method)] public class TestAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Method)] public class SetUpAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Method)] public class TearDownAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = true)]
    public class CategoryAttribute : Attribute { public CategoryAttribute(string name) { Name = name; } public string Name { get; } }
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method | AttributeTargets.Assembly)]
    public class ApartmentAttribute : Attribute { public ApartmentAttribute(System.Threading.ApartmentState state) { State = state; } public System.Threading.ApartmentState State { get; } }

    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
    public class TestCaseAttribute : Attribute
    {
        public TestCaseAttribute(object? arg) { Arguments = new[] { arg }; }
        public TestCaseAttribute(object? arg1, object? arg2) { Arguments = new[] { arg1, arg2 }; }
        public TestCaseAttribute(object? arg1, object? arg2, object? arg3) { Arguments = new[] { arg1, arg2, arg3 }; }
        public TestCaseAttribute(params object?[] args) { Arguments = args ?? new object?[] { null }; }
        public object?[] Arguments { get; }
    }

    public delegate void TestDelegate();

    public class AssertionException : Exception
    {
        public AssertionException(string message) : base(message) { }
    }

    public static class Assert
    {
        public static void AreEqual(object? expected, object? actual, string? message = null)
        {
            if (!Equals(expected, actual) && !NumericEqual(expected, actual))
            {
                Fail($"Expected: <{Fmt(expected)}> But was: <{Fmt(actual)}> {message}");
            }
        }

        public static void AreEqual(double expected, double actual, double delta, string? message = null)
        {
            if (Math.Abs(expected - actual) > delta)
            {
                Fail($"Expected: {expected} +/- {delta} But was: {actual} {message}");
            }
        }

        public static void AreNotEqual(object? expected, object? actual, string? message = null)
        {
            if (Equals(expected, actual)) Fail($"Expected not equal to <{Fmt(expected)}> {message}");
        }

        public static void IsTrue(bool condition, string? message = null) { if (!condition) Fail("Expected: True " + message); }
        public static void IsFalse(bool condition, string? message = null) { if (condition) Fail("Expected: False " + message); }
        public static void IsNull(object? o, string? message = null) { if (o != null) Fail($"Expected null but was <{Fmt(o)}> {message}"); }
        public static void IsNotNull(object? o, string? message = null) { if (o == null) Fail("Expected not null " + message); }

        public static T Throws<T>(TestDelegate code) where T : Exception
        {
            try { code(); }
            catch (T ex) { return ex; }
            catch (Exception ex) { Fail($"Expected {typeof(T).Name} but got {ex.GetType().Name}"); }
            Fail($"Expected {typeof(T).Name} but nothing was thrown");
            return null!;
        }

        public static void Contains(object? expected, System.Collections.ICollection actual, string? message = null)
        {
            foreach (object? o in actual) { if (Equals(o, expected)) return; }
            Fail($"Expected collection containing <{Fmt(expected)}> {message}");
        }
        public static void IsEmpty(System.Collections.IEnumerable actual, string? message = null)
        {
            foreach (object? o in actual) { Fail($"Expected empty but contained <{Fmt(o)}> {message}"); }
        }
        public static void Fail(string message) => throw new AssertionException(message);

        private static bool NumericEqual(object? a, object? b)
        {
            if (a is null || b is null) return false;
            if (!(a is IConvertible) || !(b is IConvertible) || a is string || b is string || a is bool || b is bool || a.GetType().IsEnum || b.GetType().IsEnum) return false;
            try { return Convert.ToDouble(a, CultureInfo.InvariantCulture) == Convert.ToDouble(b, CultureInfo.InvariantCulture); }
            catch { return false; }
        }

        private static string Fmt(object? o) => o is null ? "null" : o is string s ? "\"" + s + "\"" : o.ToString() ?? "";
    }
}

namespace NUnitShim
{
    using NUnit.Framework;

    public static class Runner
    {
        [STAThread]
        public static int Main()
        {
            int passed = 0;
            var failures = new List<string>();
            var timings = new List<(double Ms, string Name)>();
            // QUICKDATA_SKIP_CATEGORY=Long skips the long soak / stress tests (quick development runs).
            string? skip = Environment.GetEnvironmentVariable("QUICKDATA_SKIP_CATEGORY");
            int skipped = 0;
            var fixtures = typeof(Runner).Assembly.GetTypes()
                .Where(t => t.GetCustomAttribute<TestFixtureAttribute>() != null)
                .OrderBy(t => t.FullName, StringComparer.Ordinal);

            foreach (Type fixture in fixtures)
            {
                MethodInfo? setUp = fixture.GetMethods().FirstOrDefault(m => m.GetCustomAttribute<SetUpAttribute>() != null);
                MethodInfo? tearDown = fixture.GetMethods().FirstOrDefault(m => m.GetCustomAttribute<TearDownAttribute>() != null);
                foreach (MethodInfo m in fixture.GetMethods().OrderBy(x => x.MetadataToken))
                {
                    var cases = m.GetCustomAttributes<TestCaseAttribute>().Select(c => c.Arguments).ToList();
                    if (!string.IsNullOrEmpty(skip) && m.GetCustomAttributes<CategoryAttribute>().Any(c => c.Name == skip))
                    {
                        skipped += Math.Max(1, cases.Count);
                        continue;
                    }

                    if (m.GetCustomAttribute<TestAttribute>() != null && cases.Count == 0) cases.Add(Array.Empty<object?>());
                    foreach (object?[] args in cases)
                    {
                        string name = $"{fixture.Name}.{m.Name}" + (args.Length > 0 ? "(" + string.Join(", ", args.Select(a => a?.ToString() ?? "null")) + ")" : "");
                        var watch = System.Diagnostics.Stopwatch.StartNew();
                        try
                        {
                            object instance = Activator.CreateInstance(fixture)!;
                            setUp?.Invoke(instance, null);
                            try { m.Invoke(instance, Convert(args, m.GetParameters())); }
                            finally { tearDown?.Invoke(instance, null); }
                            passed++;
                        }
                        catch (TargetInvocationException ex)
                        {
                            failures.Add($"FAIL {name}: {ex.InnerException?.Message}");
                        }
                        catch (Exception ex)
                        {
                            failures.Add($"FAIL {name}: {ex.GetType().Name} {ex.Message}");
                        }

                        timings.Add((watch.Elapsed.TotalMilliseconds, name));
                    }
                }
            }

            foreach (string f in failures) Console.WriteLine(f);
            if (int.TryParse(Environment.GetEnvironmentVariable("QUICKDATA_SLOWEST"), out int top) && top > 0)
            {
                foreach (var (ms, n) in timings.OrderByDescending(x => x.Ms).Take(top)) Console.WriteLine($"SLOW {ms,8:0} ms  {n}");
            }
            Console.WriteLine($"Tests: {passed + failures.Count}, Passed: {passed}, Failed: {failures.Count}" + (skipped > 0 ? $", Skipped ({skip}): {skipped}" : ""));
            return failures.Count == 0 ? 0 : 1;
        }

        private static object?[] Convert(object?[] args, ParameterInfo[] ps)
        {
            var r = new object?[ps.Length];
            for (int i = 0; i < ps.Length; i++)
            {
                object? a = i < args.Length ? args[i] : null;
                Type t = Nullable.GetUnderlyingType(ps[i].ParameterType) ?? ps[i].ParameterType;
                r[i] = a is null || t.IsInstanceOfType(a) ? a : t.IsEnum ? Enum.ToObject(t, a) : System.Convert.ChangeType(a, t, CultureInfo.InvariantCulture);
            }
            return r;
        }
    }
}
