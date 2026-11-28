// 编译时引用公开化的程序集，这里让游戏的 Mono 跳过访问检查
#pragma warning disable CS0618
[assembly: System.Security.Permissions.SecurityPermission(System.Security.Permissions.SecurityAction.RequestMinimum, SkipVerification = true)]
[module: System.Security.UnverifiableCode]
#pragma warning restore CS0618
[assembly: System.Runtime.CompilerServices.IgnoresAccessChecksTo("Assembly-CSharp")]
[assembly: System.Runtime.CompilerServices.IgnoresAccessChecksTo("Assembly-CSharp-firstpass")]
namespace System.Runtime.CompilerServices
{
    [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
    sealed class IgnoresAccessChecksToAttribute : Attribute { public IgnoresAccessChecksToAttribute(string name) { } }
}
