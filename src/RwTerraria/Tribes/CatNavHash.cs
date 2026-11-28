using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace RwTerraria.Tribes
{
    // 按字段反射生成的整份状态哈希，新增字段自动算进去
    internal static class NavHash
    {
        private const ulong P1 = 0x100000001B3UL, P2 = 0x9E3779B97F4A7C15UL;

        internal static (ulong, ulong) Of<T>(T v)
        {
            var h = new ulong[] { 1469598103934665603UL, 0x243F6A8885A308D3UL };
            Gen<T>.Mix(v, h);
            return (h[0], h[1]);
        }

        private static void Put(ulong[] h, long x)
        {
            h[0] = (h[0] ^ (ulong)x) * P1;
            h[1] = ((h[1] + (ulong)x) * P2) ^ (h[1] >> 29);
        }

        private static void Arr<T>(T[] a, ulong[] h)
        {
            if (a == null) { Put(h, -1); return; }
            Put(h, a.Length);
            foreach (T x in a) Gen<T>.Mix(x, h);
        }

        private static class Gen<T>
        {
            internal static readonly Action<T, ulong[]> Mix = Build();

            private static Action<T, ulong[]> Build()
            {
                var v = Expression.Parameter(typeof(T)); var h = Expression.Parameter(typeof(ulong[]));
                var body = new List<Expression>();
                Emit(v, typeof(T), h, body);
                if (body.Count == 0) body.Add(Expression.Empty());
                return Expression.Lambda<Action<T, ulong[]>>(Expression.Block(body), v, h).Compile();
            }
        }

        private static readonly MethodInfo put = typeof(NavHash).GetMethod(nameof(Put), BindingFlags.NonPublic | BindingFlags.Static);
        private static readonly MethodInfo arr = typeof(NavHash).GetMethod(nameof(Arr), BindingFlags.NonPublic | BindingFlags.Static);

        private static void Emit(Expression e, Type t, ParameterExpression h, List<Expression> body)
        {
            void Add(Expression x) => body.Add(Expression.Call(put, h, x));
            if (t == typeof(bool)) Add(Expression.Condition(e, Expression.Constant(1L), Expression.Constant(0L)));
            else if (t == typeof(float) || t == typeof(double)) Add(Expression.Call(typeof(BitConverter).GetMethod(nameof(BitConverter.DoubleToInt64Bits), new[] { typeof(double) }), Expression.Convert(e, typeof(double))));
            else if (t.IsPrimitive || t.IsEnum) Add(Expression.Convert(t.IsEnum ? Expression.Convert(e, Enum.GetUnderlyingType(t)) : e, typeof(long)));
            else if (Nullable.GetUnderlyingType(t) is Type u)
            {
                Emit(Expression.Property(e, "HasValue"), typeof(bool), h, body);
                Emit(Expression.Call(e, t.GetMethod("GetValueOrDefault", Type.EmptyTypes)), u, h, body);
            }
            else if (t.IsArray) body.Add(Expression.Call(arr.MakeGenericMethod(t.GetElementType()), e, h));
            else if (!t.IsValueType) Add(Expression.Convert(Expression.Call(typeof(RuntimeHelpers).GetMethod(nameof(RuntimeHelpers.GetHashCode), new[] { typeof(object) }), Expression.Convert(e, typeof(object))), typeof(long)));
            else foreach (FieldInfo f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)) Emit(Expression.Field(e, f), f.FieldType, h, body);
        }
    }
}
