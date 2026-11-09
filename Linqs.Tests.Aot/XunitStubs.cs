// The xunit types the corefx sources name, beyond xunit.assert's. The runner calls the tests through the generated
// dispatch, so these are never read: they exist for the sources to compile.

using System;

namespace Xunit
{
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
    public class FactAttribute : Attribute
    {
        public virtual string DisplayName { get; set; }
        public virtual string Skip { get; set; }
        public virtual int Timeout { get; set; }
    }

    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
    public class TheoryAttribute : FactAttribute
    {
    }

    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
    public sealed class InlineDataAttribute : Sdk.DataAttribute
    {
        public InlineDataAttribute(params object[] data) { }
    }

    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
    public sealed class MemberDataAttribute : Sdk.DataAttribute
    {
        public MemberDataAttribute(string memberName, params object[] parameters) { }

        public Type MemberType { get; set; }
    }
}

namespace Xunit.Sdk
{
    public abstract class DataAttribute : Attribute
    {
        public virtual string Skip { get; set; }
    }
}

namespace Xunit.Abstractions
{
    public interface ITestOutputHelper
    {
        void WriteLine(string message);

        void WriteLine(string format, params object[] args);
    }
}
