using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;

namespace SourceGenerator.Generators
{
    /// <summary>
    /// 结构体克隆辅助类
    /// 负责处理值类型（结构体）的克隆逻辑
    /// </summary>
    public class StructCloneHelper
    {
        private readonly TypeCloneCodeGenerator _codeGenerator;

        public StructCloneHelper(TypeCloneCodeGenerator codeGenerator)
        {
            _codeGenerator = codeGenerator;
        }

        /// <summary>
        /// 生成值类型（结构体）的克隆代码
        /// </summary>
        public string GenerateValueTypeCloneCode(string memberName, ITypeSymbol typeSymbol, string indent)
        {
            // 获取结构体的所有字段
            var fields = _codeGenerator.GetMembersForType(typeSymbol);

            // 检查是否包含引用类型或容器类型字段
            if (!HasComplexFields(fields))
            {
                // 纯值类型，直接赋值
                return $"{indent}clone.{memberName} = this.{memberName};\r\n";
            }

            // 包含复杂字段，按照引用类型处理
            return GenerateComplexStructClone(memberName, typeSymbol, fields, indent);
        }

        /// <summary>
        /// 检查结构体是否包含复杂字段（引用类型或容器）
        /// </summary>
        private bool HasComplexFields(List<MemberInfo> fields)
        {
            foreach (var field in fields)
            {
                // 不是值类型且不是 string
                if (!field.TypeSymbol.IsValueType && field.TypeSymbol.SpecialType != SpecialType.System_String)
                {
                    return true;
                }

                // 是值类型但可能是嵌套结构体，递归检查
                if (field.TypeSymbol.IsValueType)
                {
                    var nestedFields = _codeGenerator.GetMembersForType(field.TypeSymbol);
                    if (HasComplexFields(nestedFields))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// 生成包含复杂字段的结构体克隆代码
        /// </summary>
        private string GenerateComplexStructClone(string memberName, ITypeSymbol typeSymbol, List<MemberInfo> fields, string indent)
        {
            StringBuilder sb = new StringBuilder();
            string typeName = typeSymbol.ToDisplayString();

            sb.AppendLine($"{indent}// 结构体 {memberName} 包含复杂类型，递归克隆");
            sb.AppendLine($"{indent}{{");
            sb.AppendLine($"{indent}    var tempStruct = new {typeName}();");

            foreach (var field in fields)
            {
                string fieldCloneCode = GenerateStructFieldClone($"this.{memberName}", "tempStruct", field, indent + "    ");
                sb.Append(fieldCloneCode);
            }

            sb.AppendLine($"{indent}    clone.{memberName} = tempStruct;");
            sb.AppendLine($"{indent}}}");

            return sb.ToString();
        }

        /// <summary>
        /// 生成结构体字段的克隆代码（递归处理）
        /// </summary>
        public string GenerateStructFieldClone(string sourcePrefix, string targetPrefix, MemberInfo field, string indent)
        {
            StringBuilder sb = new StringBuilder();

            // 值类型（基本类型或结构体）
            if (field.TypeSymbol.IsValueType)
            {
                var nestedFields = _codeGenerator.GetMembersForType(field.TypeSymbol);
                if (!HasComplexFields(nestedFields))
                {
                    // 纯值类型，直接赋值
                    sb.AppendLine($"{indent}{targetPrefix}.{field.Name} = {sourcePrefix}.{field.Name};");
                }
                else
                {
                    // 嵌套结构体包含复杂字段，递归克隆
                    string fieldTypeName = field.TypeSymbol.ToDisplayString();
                    sb.AppendLine($"{indent}{{");
                    sb.AppendLine($"{indent}    var tempNested = new {fieldTypeName}();");

                    foreach (var nestedField in nestedFields)
                    {
                        string nestedCode = GenerateStructFieldClone($"{sourcePrefix}.{field.Name}", "tempNested", nestedField, indent + "    ");
                        sb.Append(nestedCode);
                    }

                    sb.AppendLine($"{indent}    {targetPrefix}.{field.Name} = tempNested;");
                    sb.AppendLine($"{indent}}}");
                }
            }
            // string 类型
            else if (field.TypeSymbol.SpecialType == SpecialType.System_String)
            {
                sb.AppendLine($"{indent}{targetPrefix}.{field.Name} = {sourcePrefix}.{field.Name};");
            }
            // 引用类型（包括容器）
            else
            {
                // 检查是否是容器类型
                if (field.TypeSymbol is INamedTypeSymbol namedType && namedType.IsGenericType)
                {
                    string genericTypeName = namedType.ConstructedFrom.ToDisplayString();

                    // List
                    if (genericTypeName == "System.Collections.Generic.List<T>")
                    {
                        var elementType = namedType.TypeArguments[0];
                        sb.Append(GenerateStructListFieldClone(sourcePrefix, targetPrefix, field.Name, elementType, indent));
                        return sb.ToString();
                    }

                    // Dictionary
                    if (genericTypeName == "System.Collections.Generic.Dictionary<TKey, TValue>")
                    {
                        var keyType = namedType.TypeArguments[0];
                        var valueType = namedType.TypeArguments[1];
                        sb.Append(GenerateStructDictionaryFieldClone(sourcePrefix, targetPrefix, field.Name, keyType, valueType, indent));
                        return sb.ToString();
                    }

                    // HashSet
                    if (genericTypeName == "System.Collections.Generic.HashSet<T>")
                    {
                        var elementType = namedType.TypeArguments[0];
                        sb.Append(GenerateStructHashSetFieldClone(sourcePrefix, targetPrefix, field.Name, elementType, indent));
                        return sb.ToString();
                    }

                    // Queue
                    if (genericTypeName == "System.Collections.Generic.Queue<T>")
                    {
                        var elementType = namedType.TypeArguments[0];
                        sb.Append(GenerateStructQueueFieldClone(sourcePrefix, targetPrefix, field.Name, elementType, indent));
                        return sb.ToString();
                    }

                    // Stack
                    if (genericTypeName == "System.Collections.Generic.Stack<T>")
                    {
                        var elementType = namedType.TypeArguments[0];
                        sb.Append(GenerateStructStackFieldClone(sourcePrefix, targetPrefix, field.Name, elementType, indent));
                        return sb.ToString();
                    }
                }

                // 普通引用类型
                string refTypeName = field.TypeSymbol.ToDisplayString();
                sb.AppendLine($"{indent}if({sourcePrefix}.{field.Name} != null)");
                sb.AppendLine($"{indent}{{");
                sb.AppendLine($"{indent}    var temp{field.Name} = ObjectCache.Ensure<{refTypeName}>();");

                var refMembers = _codeGenerator.GetMembersForType(field.TypeSymbol);
                foreach (var refMember in refMembers)
                {
                    string memberCode = _codeGenerator.GenerateMemberAssignment($"{sourcePrefix}.{field.Name}", $"temp{field.Name}", refMember, indent + "    ");
                    sb.Append(memberCode);
                }

                sb.AppendLine($"{indent}    {targetPrefix}.{field.Name} = temp{field.Name};");
                sb.AppendLine($"{indent}}}");
            }

            return sb.ToString();
        }

        /// <summary>
        /// 生成结构体中 List 字段的克隆代码
        /// </summary>
        private string GenerateStructListFieldClone(string sourcePrefix, string targetPrefix, string fieldName, ITypeSymbol elementType, string indent)
        {
            StringBuilder sb = new StringBuilder();
            string elementTypeName = elementType.ToDisplayString();

            sb.AppendLine($"{indent}if({sourcePrefix}.{fieldName} != null)");
            sb.AppendLine($"{indent}{{");
            sb.AppendLine($"{indent}    {targetPrefix}.{fieldName} = ObjectCache.Ensure<System.Collections.Generic.List<{elementTypeName}>>();");

            // 检查元素类型
            if (IsSimpleType(elementType))
            {
                sb.AppendLine($"{indent}    {targetPrefix}.{fieldName}.AddRange({sourcePrefix}.{fieldName});");
            }
            else
            {
                sb.AppendLine($"{indent}    foreach(var item in {sourcePrefix}.{fieldName})");
                sb.AppendLine($"{indent}    {{");
                sb.Append(GenerateElementCloneInStruct("item", elementType, $"{targetPrefix}.{fieldName}.Add", indent + "        "));
                sb.AppendLine($"{indent}    }}");
            }

            sb.AppendLine($"{indent}}}");
            return sb.ToString();
        }

        /// <summary>
        /// 生成结构体中 Dictionary 字段的克隆代码
        /// </summary>
        private string GenerateStructDictionaryFieldClone(string sourcePrefix, string targetPrefix, string fieldName, ITypeSymbol keyType, ITypeSymbol valueType, string indent)
        {
            StringBuilder sb = new StringBuilder();
            string keyTypeName = keyType.ToDisplayString();
            string valueTypeName = valueType.ToDisplayString();

            bool keyIsSimple = IsSimpleType(keyType);
            bool valueIsSimple = IsSimpleType(valueType);

            sb.AppendLine($"{indent}if({sourcePrefix}.{fieldName} != null)");
            sb.AppendLine($"{indent}{{");
            sb.AppendLine($"{indent}    {targetPrefix}.{fieldName} = ObjectCache.Ensure<System.Collections.Generic.Dictionary<{keyTypeName}, {valueTypeName}>>();");
            sb.AppendLine($"{indent}    foreach(var kvp in {sourcePrefix}.{fieldName})");
            sb.AppendLine($"{indent}    {{");

            if (keyIsSimple && valueIsSimple)
            {
                sb.AppendLine($"{indent}        {targetPrefix}.{fieldName}.Add(kvp.Key, kvp.Value);");
            }
            else
            {
                sb.AppendLine($"{indent}        // TODO: Dictionary with complex key/value");
            }

            sb.AppendLine($"{indent}    }}");
            sb.AppendLine($"{indent}}}");
            return sb.ToString();
        }

        /// <summary>
        /// 生成结构体中 HashSet 字段的克隆代码
        /// </summary>
        private string GenerateStructHashSetFieldClone(string sourcePrefix, string targetPrefix, string fieldName, ITypeSymbol elementType, string indent)
        {
            StringBuilder sb = new StringBuilder();
            string elementTypeName = elementType.ToDisplayString();

            sb.AppendLine($"{indent}if({sourcePrefix}.{fieldName} != null)");
            sb.AppendLine($"{indent}{{");
            sb.AppendLine($"{indent}    {targetPrefix}.{fieldName} = ObjectCache.Ensure<System.Collections.Generic.HashSet<{elementTypeName}>>();");
            sb.AppendLine($"{indent}    foreach(var item in {sourcePrefix}.{fieldName})");
            sb.AppendLine($"{indent}    {{");
            sb.Append(GenerateElementCloneInStruct("item", elementType, $"{targetPrefix}.{fieldName}.Add", indent + "        "));
            sb.AppendLine($"{indent}    }}");
            sb.AppendLine($"{indent}}}");
            return sb.ToString();
        }

        /// <summary>
        /// 生成结构体中 Queue 字段的克隆代码
        /// </summary>
        private string GenerateStructQueueFieldClone(string sourcePrefix, string targetPrefix, string fieldName, ITypeSymbol elementType, string indent)
        {
            StringBuilder sb = new StringBuilder();
            string elementTypeName = elementType.ToDisplayString();

            sb.AppendLine($"{indent}if({sourcePrefix}.{fieldName} != null)");
            sb.AppendLine($"{indent}{{");
            sb.AppendLine($"{indent}    {targetPrefix}.{fieldName} = ObjectCache.Ensure<System.Collections.Generic.Queue<{elementTypeName}>>();");
            sb.AppendLine($"{indent}    foreach(var item in {sourcePrefix}.{fieldName})");
            sb.AppendLine($"{indent}    {{");
            sb.Append(GenerateElementCloneInStruct("item", elementType, $"{targetPrefix}.{fieldName}.Enqueue", indent + "        "));
            sb.AppendLine($"{indent}    }}");
            sb.AppendLine($"{indent}}}");
            return sb.ToString();
        }

        /// <summary>
        /// 生成结构体中 Stack 字段的克隆代码
        /// </summary>
        private string GenerateStructStackFieldClone(string sourcePrefix, string targetPrefix, string fieldName, ITypeSymbol elementType, string indent)
        {
            StringBuilder sb = new StringBuilder();
            string elementTypeName = elementType.ToDisplayString();

            sb.AppendLine($"{indent}if({sourcePrefix}.{fieldName} != null)");
            sb.AppendLine($"{indent}{{");
            sb.AppendLine($"{indent}    var tempStack = ObjectCache.Ensure<System.Collections.Generic.Stack<{elementTypeName}>>();");
            sb.AppendLine($"{indent}    foreach(var item in {sourcePrefix}.{fieldName})");
            sb.AppendLine($"{indent}    {{");
            sb.Append(GenerateElementCloneInStruct("item", elementType, "tempStack.Push", indent + "        "));
            sb.AppendLine($"{indent}    }}");
            sb.AppendLine($"{indent}    foreach(var item in tempStack)");
            sb.AppendLine($"{indent}    {{");
            sb.AppendLine($"{indent}        {targetPrefix}.{fieldName}.Push(item);");
            sb.AppendLine($"{indent}    }}");
            sb.AppendLine($"{indent}}}");
            return sb.ToString();
        }

        /// <summary>
        /// 生成结构体容器中元素的克隆代码
        /// </summary>
        private string GenerateElementCloneInStruct(string itemName, ITypeSymbol elementType, string addMethod, string indent)
        {
            StringBuilder sb = new StringBuilder();
            string elementTypeName = elementType.ToDisplayString();

            if (IsSimpleType(elementType))
            {
                sb.AppendLine($"{indent}{addMethod}({itemName});");
            }
            else if (elementType.IsValueType)
            {
                // 结构体
                sb.AppendLine($"{indent}var tempItem = new {elementTypeName}();");
                var fields = _codeGenerator.GetMembersForType(elementType);
                foreach (var field in fields)
                {
                    string fieldCode = GenerateStructFieldClone(itemName, "tempItem", field, indent);
                    sb.Append(fieldCode);
                }
                sb.AppendLine($"{indent}{addMethod}(tempItem);");
            }
            else
            {
                // 引用类型
                sb.AppendLine($"{indent}if({itemName} != null)");
                sb.AppendLine($"{indent}{{");
                sb.AppendLine($"{indent}    var tempItem = ObjectCache.Ensure<{elementTypeName}>();");

                var members = _codeGenerator.GetMembersForType(elementType);
                foreach (var member in members)
                {
                    string memberCode = _codeGenerator.GenerateMemberAssignment(itemName, "tempItem", member, indent + "    ");
                    sb.Append(memberCode);
                }

                sb.AppendLine($"{indent}    {addMethod}(tempItem);");
                sb.AppendLine($"{indent}}}");
            }

            return sb.ToString();
        }

        /// <summary>
        /// 检查是否是简单类型
        /// </summary>
        private bool IsSimpleType(ITypeSymbol typeSymbol)
        {
            if (typeSymbol.SpecialType == SpecialType.System_String)
            {
                return true;
            }

            if (!typeSymbol.IsValueType)
            {
                return false;
            }

            var fields = _codeGenerator.GetMembersForType(typeSymbol);
            return !HasComplexFields(fields);
        }
    }
}
