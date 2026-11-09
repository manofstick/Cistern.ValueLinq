using System;
using System.Numerics;

namespace Cistern.ValueLinq.Maths
{
    /// <summary>
    /// Facts about a numeric type that the aggregators branch on. A readonly static is a constant to the JIT once
    /// the class is initialised, so the branch it guards is resolved per instantiation.
    /// </summary>
    /// <remarks>
    /// Each is found by arithmetic rather than by the interfaces <typeparamref name="T"/> implements: under native
    /// AOT the trimmer may drop those from <see cref="Type.GetInterfaces"/>.
    /// </remarks>
    static class Number<T>
        where T : struct, INumber<T>
    {
        /// <summary>The type holds whole numbers only, so a sum is order-independent and can overflow.</summary>
        public static readonly bool IsIntegral = T.One / (T.One + T.One) == T.Zero;

        /// <summary>An unsigned type wraps below zero.</summary>
        public static readonly bool IsSigned = T.IsNegative(unchecked(T.Zero - T.One));
    }

    static class Number
    {
        /// <summary>
        /// A floating point sum is divided before it is narrowed (a float average is computed in double); an integer
        /// sum is widened first, since dividing it by the count would be an integer division.
        /// </summary>
        public static TQuotient Divide<TAccumulator, TQuotient>(TAccumulator sum, long count)
            where TAccumulator : struct, INumber<TAccumulator>
            where TQuotient : struct, INumber<TQuotient>
            => Number<TAccumulator>.IsIntegral
                ? TQuotient.CreateChecked(sum) / TQuotient.CreateChecked(count)
                : TQuotient.CreateChecked(sum / TAccumulator.CreateChecked(count));
    }
}
