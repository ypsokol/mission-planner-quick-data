// Mission Planner reader: read-only member access by name (fields and property getters only, cached per type).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;

namespace QuickData.Core
{
    public partial class ReflectionTelemetrySource
    {
        private readonly Dictionary<(Type Type, string Name, bool Static), Accessor?> _cache =
            new Dictionary<(Type, string, bool), Accessor?>();

        private readonly HashSet<string> _reportedMissing = new HashSet<string>(StringComparer.Ordinal);

        private void ReportMissing(string full)
        {
            if (_reportedMissing.Add(full))
            {
                _onMissingOptional?.Invoke(full);
            }
        }

        /// <summary>Converts any integral value (byte, int, uint, long…) to long; null if not integral.</summary>
        public static long? ToInteger(object? value)
        {
            switch (value)
            {
                case byte b: return b;
                case sbyte sb: return sb;
                case short s: return s;
                case ushort us: return us;
                case int i: return i;
                case uint ui: return ui;
                case long l: return l;
                case ulong ul when ul <= long.MaxValue: return (long)ul;
                default: return null;
            }
        }

        /// <summary>Converts any numeric value (float, double, int, decimal…) to double; NaN otherwise.</summary>
        public static double ToNumber(object? value)
        {
            switch (value)
            {
                case null: return double.NaN;
                case bool _: return double.NaN;
                case string _: return double.NaN;
                case char _: return double.NaN;
                case IConvertible c:
                    try
                    {
                        return c.ToDouble(CultureInfo.InvariantCulture);
                    }
                    catch (FormatException)
                    {
                        return double.NaN;
                    }
                    catch (InvalidCastException)
                    {
                        return double.NaN;
                    }
                    catch (OverflowException)
                    {
                        return double.NaN;
                    }

                default: return double.NaN;
            }
        }

        private long RequiredInteger(object target, string name)
        {
            object? v = Required(target.GetType(), target, name);
            long? n = ToInteger(v);
            if (n is null)
            {
                throw new MissingMemberException(target.GetType().Name + "." + name + " is not an integer");
            }

            return n.Value;
        }

        private object? Required(Type type, object? target, string name, bool isStatic = false)
        {
            Accessor? a = Resolve(type, name, isStatic);
            if (a is null)
            {
                throw new MissingMemberException(type.Name + "." + name + " not found");
            }

            return a.Get(target);
        }

        private object? Optional(Type type, object? target, string name, bool isStatic = false)
        {
            Accessor? a = Resolve(type, name, isStatic);
            if (a is null)
            {
                ReportMissing(type.Name + "." + name);
                return null;
            }

            try
            {
                return a.Get(target);
            }
#pragma warning disable CA1031 // one failing display value must not take the others down
            catch (Exception ex)
#pragma warning restore CA1031
            {
                ReportMissing(type.Name + "." + name + " failed: " + ex.GetType().Name);
                return null; // shown as "--"
            }
        }

        private double OptionalNumber(Type type, object? target, string name, bool isStatic = false, double fallback = double.NaN)
        {
            object? v = Optional(type, target, name, isStatic);
            return v is null ? fallback : ToNumber(v);
        }

        private Accessor? Resolve(Type type, string name, bool isStatic)
        {
            if (!Allowed.Contains(name))
            {
                throw new InvalidOperationException("member not on the read-only allowlist: " + name);
            }

            var key = (type, name, isStatic);
            if (_cache.TryGetValue(key, out Accessor? cached))
            {
                return cached;
            }

            Accessor? found = Accessor.Find(type, name, isStatic);
            _cache[key] = found;
            return found;
        }

        /// <summary>A public field or a public property getter. Nothing else can be reached.</summary>
        private sealed class Accessor
        {
            private readonly FieldInfo? _field;
            private readonly PropertyInfo? _property;

            private Accessor(FieldInfo? field, PropertyInfo? property)
            {
                _field = field;
                _property = property;
            }

            public object? Get(object? target)
            {
                if (_field != null)
                {
                    return _field.GetValue(target);
                }

                try
                {
                    return _property!.GetValue(target, null); // getter only
                }
                catch (TargetInvocationException ex) when (ex.InnerException != null)
                {
                    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
                    throw; // unreachable
                }
            }

            /// <summary>Most-derived public property with a getter and no index; otherwise a public field.</summary>
            public static Accessor? Find(Type type, string name, bool isStatic)
            {
                BindingFlags flags = BindingFlags.Public | BindingFlags.DeclaredOnly |
                                     (isStatic ? BindingFlags.Static : BindingFlags.Instance);
                for (Type? t = type; t != null; t = t.BaseType)
                {
                    PropertyInfo? p = t.GetProperty(name, flags);
                    if (p != null && p.GetIndexParameters().Length == 0 && p.GetGetMethod() != null)
                    {
                        return new Accessor(null, p);
                    }

                    FieldInfo? f = t.GetField(name, flags);
                    if (f != null)
                    {
                        return new Accessor(f, null);
                    }
                }

                return null;
            }
        }
    }
}
