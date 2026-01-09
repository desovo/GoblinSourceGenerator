using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;

namespace SourceGenerator.Generators
{
    /// <summary>
    /// 类型克隆代码生成器
    /// 负责生成各种类型的克隆代码
    /// </summary>
    public class TypeCloneCodeGenerator
    {
        private readonly StructCloneHelper _structHelper;
        private readonly ContainerCloneHelper _containerHelper;

        public TypeCloneCodeGenerator()
        {
            _structHelper = new StructCloneHelper(this);
            _containerHelper = new ContainerCloneHelper(this);
        }

        /// <summary>
        /// 为成员生成克隆代码
        /// </summary>
        public string GenerateCloneCodeForMember(string memberName, ITypeSymbol typeSymbol)
        {
            const string indent = "            "; // 12 空格 - OnClone 方法体内
            return GenerateCloneCodeForMember(memberName, typeSymbol, indent);
        }

        /// <summary>
        /// 为成员生成克隆代码（带缩进）
        /// </summary>
        public string GenerateCloneCodeForMember(string memberName, ITypeSymbol typeSymbol, string indent)
        {
            // null 类型
            if (typeSymbol == null)
            {
                return $"{indent}clone.{memberName} = this.{memberName};\r\n";
            }

            // string 类型
            if (typeSymbol.SpecialType == SpecialType.System_String)
            {
                return $"{indent}clone.{memberName} = this.{memberName};\r\n";
            }

            // 值类型（结构体、基本类型）
            if (typeSymbol.IsValueType)
            {
                return _structHelper.GenerateValueTypeCloneCode(memberName, typeSymbol, indent);
            }

            // 数组
            if (typeSymbol is IArrayTypeSymbol arrayType)
            {
                return GenerateArrayCloneCode(memberName, arrayType, indent);
            }

            // 泛型容器
            if (typeSymbol is INamedTypeSymbol namedType && namedType.IsGenericType)
            {
                string genericTypeName = namedType.ConstructedFrom.ToDisplayString();

                if (genericTypeName == "System.Collections.Generic.List<T>")
                {
                    return _containerHelper.GenerateListCloneCode(memberName, namedType.TypeArguments[0], indent);
                }

                if (genericTypeName == "System.Collections.Generic.Dictionary<TKey, TValue>")
                {
                    return _containerHelper.GenerateDictionaryCloneCode(memberName, namedType.TypeArguments[0], namedType.TypeArguments[1], indent);
                }

                if (genericTypeName == "System.Collections.Generic.HashSet<T>")
                {
                    return _containerHelper.GenerateHashSetCloneCode(memberName, namedType.TypeArguments[0], indent);
                }

                if (genericTypeName == "System.Collections.Generic.Queue<T>")
                {
                    return _containerHelper.GenerateQueueCloneCode(memberName, namedType.TypeArguments[0], indent);
                }

                if (genericTypeName == "System.Collections.Generic.Stack<T>")
                {
                    return _containerHelper.GenerateStackCloneCode(memberName, namedType.TypeArguments[0], indent);
                }
            }

            // 引用类型
            return GenerateReferenceTypeCloneCode(memberName, typeSymbol, indent);
        }

        /// <summary>
        /// 生成引用类型的克隆代码
        /// </summary>
        public string GenerateReferenceTypeCloneCode(string memberName, ITypeSymbol typeSymbol, string indent)
        {
            StringBuilder sb = new StringBuilder();
            string typeName = typeSymbol.ToDisplayString();
            var members = GetMembersForType(typeSymbol);

            sb.AppendLine($"{indent}if(this.{memberName} != null)");
            sb.AppendLine($"{indent}{{");
            sb.AppendLine($"{indent}    var temp{memberName} = ObjectCache.Ensure<{typeName}>();");

            foreach (var member in members)
            {
                string memberCloneCode = GenerateMemberAssignment($"this.{memberName}", $"temp{memberName}", member, indent + "    ");
                sb.Append(memberCloneCode);
            }

            sb.AppendLine($"{indent}    clone.{memberName} = temp{memberName};");
            sb.AppendLine($"{indent}}}");

            return sb.ToString();
        }

        /// <summary>
        /// 生成成员赋值代码（递归处理）
        /// </summary>
        public string GenerateMemberAssignment(string sourcePrefix, string targetPrefix, MemberInfo member, string indent)
        {
            StringBuilder sb = new StringBuilder();

            // 基本类型和 string
            if (member.TypeSymbol.IsValueType)
            {
                // 检查结构体是否包含引用类型
                var fields = GetMembersForType(member.TypeSymbol);
                bool hasReferenceFields = fields.Any(f => !f.TypeSymbol.IsValueType && f.TypeSymbol.SpecialType != SpecialType.System_String);

                if (!hasReferenceFields)
                {
                    // 纯值类型，直接赋值
                    sb.AppendLine($"{indent}{targetPrefix}.{member.Name} = {sourcePrefix}.{member.Name};");
                }
                else
                {
                    // 结构体包含引用类型，递归克隆
                    sb.Append(_structHelper.GenerateStructFieldClone(sourcePrefix, targetPrefix, member, indent));
                }
            }
            else if (member.TypeSymbol.SpecialType == SpecialType.System_String)
            {
                sb.AppendLine($"{indent}{targetPrefix}.{member.Name} = {sourcePrefix}.{member.Name};");
            }
            else
            {
                // 引用类型，递归克隆
                string refTypeName = member.TypeSymbol.ToDisplayString();
                sb.AppendLine($"{indent}if({sourcePrefix}.{member.Name} != null)");
                sb.AppendLine($"{indent}{{");
                sb.AppendLine($"{indent}    var temp{member.Name} = ObjectCache.Ensure<{refTypeName}>();");

                var refMembers = GetMembersForType(member.TypeSymbol);
                foreach (var refMember in refMembers)
                {
                    string nestedCode = GenerateMemberAssignment($"{sourcePrefix}.{member.Name}", $"temp{member.Name}", refMember, indent + "    ");
                    sb.Append(nestedCode);
                }

                sb.AppendLine($"{indent}    {targetPrefix}.{member.Name} = temp{member.Name};");
                sb.AppendLine($"{indent}}}");
            }

            return sb.ToString();
        }

        /// <summary>
        /// 生成数组克隆代码
        /// </summary>
        private string GenerateArrayCloneCode(string memberName, IArrayTypeSymbol arrayType, string indent)
        {
            var elementType = arrayType.ElementType;
            string elementTypeName = elementType.ToDisplayString();

            StringBuilder sb = new StringBuilder();
            sb.AppendLine($"{indent}if(this.{memberName} != null)");
            sb.AppendLine($"{indent}{{");
            sb.AppendLine($"{indent}    clone.{memberName} = ({elementTypeName}[])this.{memberName}.Clone();");
            sb.AppendLine($"{indent}}}");

            return sb.ToString();
        }

        /// <summary>
        /// 获取类型的所有可克隆成员
        /// </summary>
        public List<MemberInfo> GetMembersForType(ITypeSymbol typeSymbol)
        {
            var members = new List<MemberInfo>();

            // 公共字段
            var fields = typeSymbol.GetMembers()
                .OfType<IFieldSymbol>()
                .Where(f => !f.IsStatic && !f.IsConst && f.DeclaredAccessibility == Accessibility.Public);

            foreach (var field in fields)
            {
                members.Add(new MemberInfo { Name = field.Name, TypeSymbol = field.Type });
            }

            // 公共属性（可写）
            var properties = typeSymbol.GetMembers()
                .OfType<IPropertySymbol>()
                .Where(p => !p.IsStatic &&
                           p.DeclaredAccessibility == Accessibility.Public &&
                           p.SetMethod != null &&
                           p.SetMethod.DeclaredAccessibility == Accessibility.Public);

            foreach (var property in properties)
            {
                members.Add(new MemberInfo { Name = property.Name, TypeSymbol = property.Type });
            }

            return members;
        }
    }

    /// <summary>
    /// 成员信息
    /// </summary>
    public class MemberInfo
    {
        public string Name { get; set; }
        public ITypeSymbol TypeSymbol { get; set; }
    }
}
