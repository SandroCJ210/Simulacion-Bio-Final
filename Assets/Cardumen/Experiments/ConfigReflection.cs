using System;
using System.Globalization;
using System.Reflection;
using System.Text;

namespace Cardumen
{
    // Deep copy and JSON dump of the serializable settings classes (public instance
    // fields: numbers, bools, enums, Vector3 and nested settings objects). Works without
    // Unity's native JsonUtility, so the headless runner can use it too.
    public static class ConfigReflection
    {
        private const BindingFlags Fields = BindingFlags.Public | BindingFlags.Instance;

        public static T Clone<T>(T source) where T : class
        {
            return (T)CloneObject(source);
        }

        private static object CloneObject(object source)
        {
            if (source == null)
                return null;
            Type type = source.GetType();
            if (type.IsValueType || type == typeof(string))
                return source;
            object copy = Activator.CreateInstance(type);
            foreach (FieldInfo field in type.GetFields(Fields))
                field.SetValue(copy, CloneObject(field.GetValue(source)));
            return copy;
        }

        public static void WriteJson(StringBuilder json, object value, int depth)
        {
            switch (value)
            {
                case null:
                    json.Append("null");
                    return;
                case float f:
                    json.Append(f.ToString("R", CultureInfo.InvariantCulture));
                    return;
                case double d:
                    json.Append(d.ToString("R", CultureInfo.InvariantCulture));
                    return;
                case bool b:
                    json.Append(b ? "true" : "false");
                    return;
                case string s:
                    json.Append(ExperimentRunner.Quote(s));
                    return;
                case Enum e:
                    json.Append(ExperimentRunner.Quote(e.ToString()));
                    return;
                case IFormattable n when value.GetType().IsPrimitive:
                    json.Append(n.ToString(null, CultureInfo.InvariantCulture));
                    return;
            }

            FieldInfo[] fields = value.GetType().GetFields(Fields);
            string indent = new string(' ', 2 * (depth + 1));
            json.Append("{\n");
            for (int i = 0; i < fields.Length; i++)
            {
                json.Append(indent).Append(ExperimentRunner.Quote(fields[i].Name)).Append(": ");
                WriteJson(json, fields[i].GetValue(value), depth + 1);
                json.Append(i + 1 < fields.Length ? ",\n" : "\n");
            }
            json.Append(' ', 2 * depth).Append('}');
        }
    }
}
