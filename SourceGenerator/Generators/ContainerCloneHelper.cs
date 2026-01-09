using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;

namespace SourceGenerator.Generators
{
    /// <summary>
    /// 容器克隆辅助类
    /// 负责处理 List, Dictionary, HashSet, Queue, Stack 等容器的克隆
    /// </summary>
    public class ContainerCloneHelper
    {
        private readonly TypeCloneCodeGenerator _codeGenerator;

        public ContainerCloneHelper(TypeCloneCodeGenerator codeGenerator)
        {
            _codeGenerator = codeGenerator;
        }

        /// <summary>
        /// 生成 List 克隆代码
        /// </summary>
        public string GenerateListCloneCode(string memberName, ITypeSymbol elementType, string indent)
        {
            StringBuilder sb = new StringBuilder();

            if (IsSimpleType(elementType))
            {
                // 简单类型使用 AddRange
                sb.AppendLine($"{indent}clone.{memberName}.AddRange(this.{memberName});");
            }
            else
            {
                // 复杂类型逐个克隆
                sb.AppendLine($"{indent}foreach(var item in this.{memberName})");
                sb.AppendLine($"{indent}{{");
                sb.Append(GenerateElementClone("item", elementType, $"clone.{memberName}.Add", indent + "    "));
                sb.AppendLine($"{indent}}}");
            }

            return sb.ToString();
        }

        /// <summary>
        /// 生成 Dictionary 克隆代码
        /// </summary>
        public string GenerateDictionaryCloneCode(string memberName, ITypeSymbol keyType, ITypeSymbol valueType, string indent)
        {
            StringBuilder sb = new StringBuilder();

            bool keyIsSimple = IsSimpleType(keyType);
            bool valueIsSimple = IsSimpleType(valueType);

            sb.AppendLine($"{indent}foreach(var kvp in this.{memberName})");
            sb.AppendLine($"{indent}{{");

            if (keyIsSimple && valueIsSimple)
            {
                // 键值都是简单类型
                sb.AppendLine($"{indent}    clone.{memberName}.Add(kvp.Key, kvp.Value);");
            }
            else if (keyIsSimple && !valueIsSimple)
            {
                // 键简单，值复杂
                sb.Append(GenerateComplexValueDictionaryClone(memberName, valueType, indent + "    "));
            }
            else if (!keyIsSimple && valueIsSimple)
            {
                // 键复杂，值简单
                sb.Append(GenerateComplexKeyDictionaryClone(memberName, keyType, indent + "    "));
            }
            else
            {
                // 键值都复杂
                sb.Append(GenerateComplexKeyValueDictionaryClone(memberName, keyType, valueType, indent + "    "));
            }

            sb.AppendLine($"{indent}}}");

            return sb.ToString();
        }

        /// <summary>
        /// 生成 HashSet 克隆代码
        /// </summary>
        public string GenerateHashSetCloneCode(string memberName, ITypeSymbol elementType, string indent)
        {
            StringBuilder sb = new StringBuilder();

            sb.AppendLine($"{indent}foreach(var item in this.{memberName})");
            sb.AppendLine($"{indent}{{");
            sb.Append(GenerateElementClone("item", elementType, $"clone.{memberName}.Add", indent + "    "));
            sb.AppendLine($"{indent}}}");

            return sb.ToString();
        }

        /// <summary>
        /// 生成 Queue 克隆代码
        /// </summary>
        public string GenerateQueueCloneCode(string memberName, ITypeSymbol elementType, string indent)
        {
            StringBuilder sb = new StringBuilder();

            sb.AppendLine($"{indent}foreach(var item in this.{memberName})");
            sb.AppendLine($"{indent}{{");
            sb.Append(GenerateElementClone("item", elementType, $"clone.{memberName}.Enqueue", indent + "    "));
            sb.AppendLine($"{indent}}}");

            return sb.ToString();
        }

        /// <summary>
        /// 生成 Stack 克隆代码
        /// </summary>
        public string GenerateStackCloneCode(string memberName, ITypeSymbol elementType, string indent)
        {
            StringBuilder sb = new StringBuilder();
            string elementTypeName = elementType.ToDisplayString();
            
            // 使用成员名生成唯一的临时变量名，避免重复
            string tempStackName = $"tempstack{memberName}";

            // 使用临时 Stack 保持顺序
            sb.AppendLine($"{indent}var {tempStackName} = ObjectCache.Ensure<Stack<{elementTypeName}>>();");
            sb.AppendLine($"{indent}foreach(var item in this.{memberName})");
            sb.AppendLine($"{indent}{{");
            sb.Append(GenerateElementClone("item", elementType, $"{tempStackName}.Push", indent + "    "));
            sb.AppendLine($"{indent}}}");

            sb.AppendLine($"{indent}foreach(var item in {tempStackName})");
            sb.AppendLine($"{indent}{{");
            sb.AppendLine($"{indent}    clone.{memberName}.Push(item);");
            sb.AppendLine($"{indent}}}");

            return sb.ToString();
        }

        /// <summary>
        /// 生成元素克隆代码
        /// </summary>
        private string GenerateElementClone(string itemName, ITypeSymbol elementType, string addMethod, string indent)
        {
            StringBuilder sb = new StringBuilder();
            string elementTypeName = elementType.ToDisplayString();

            if (IsSimpleType(elementType))
            {
                // 简单类型直接添加
                sb.AppendLine($"{indent}{addMethod}({itemName});");
            }
            else if (elementType.IsValueType)
            {
                // 结构体
                var fields = _codeGenerator.GetMembersForType(elementType);
                sb.AppendLine($"{indent}var tempitem = new {elementTypeName}();");

                foreach (var field in fields)
                {
                    string fieldCode = GenerateStructFieldCloneInContainer(itemName, "tempitem", field, indent);
                    sb.Append(fieldCode);
                }

                sb.AppendLine($"{indent}{addMethod}(tempitem);");
            }
            else
            {
                // 引用类型
                sb.AppendLine($"{indent}if({itemName} != null)");
                sb.AppendLine($"{indent}{{");
                sb.AppendLine($"{indent}    var tempitem = ObjectCache.Ensure<{elementTypeName}>();");

                var members = _codeGenerator.GetMembersForType(elementType);
                foreach (var member in members)
                {
                    string memberCode = _codeGenerator.GenerateMemberAssignment(itemName, "tempitem", member, indent + "    ");
                    sb.Append(memberCode);
                }

                sb.AppendLine($"{indent}    {addMethod}(tempitem);");
                sb.AppendLine($"{indent}}}");
            }

            return sb.ToString();
        }

        /// <summary>
        /// 生成容器中结构体字段的克隆代码
        /// </summary>
        private string GenerateStructFieldCloneInContainer(string sourcePrefix, string targetPrefix, MemberInfo field, string indent)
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
                    sb.AppendLine($"{indent}    var tempnested = new {fieldTypeName}();");

                    foreach (var nestedField in nestedFields)
                    {
                        string nestedCode = GenerateStructFieldCloneInContainer($"{sourcePrefix}.{field.Name}", "tempnested", nestedField, indent + "    ");
                        sb.Append(nestedCode);
                    }

                    sb.AppendLine($"{indent}    {targetPrefix}.{field.Name} = tempnested;");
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
                        sb.Append(GenerateContainerFieldInStructElement(sourcePrefix, targetPrefix, field.Name, elementType, "List", indent));
                        return sb.ToString();
                    }

                    // 其他容器类型...
                }

                // 普通引用类型
                string refTypeName = field.TypeSymbol.ToDisplayString();
                sb.AppendLine($"{indent}if({sourcePrefix}.{field.Name} != null)");
                sb.AppendLine($"{indent}{{");
                sb.AppendLine($"{indent}    var temp{field.Name} = ObjectCache.Ensure<{refTypeName}>();");

                var refMembers = _codeGenerator.GetMembersForType(field.TypeSymbol);
                foreach (var refMember in refMembers)
                {
                    if (refMember.TypeSymbol.IsValueType || refMember.TypeSymbol.SpecialType == SpecialType.System_String)
                    {
                        sb.AppendLine($"{indent}    temp{field.Name}.{refMember.Name} = {sourcePrefix}.{field.Name}.{refMember.Name};");
                    }
                }

                sb.AppendLine($"{indent}    {targetPrefix}.{field.Name} = temp{field.Name};");
                sb.AppendLine($"{indent}}}");
            }

            return sb.ToString();
        }

        /// <summary>
        /// 生成容器元素中的容器字段克隆代码
        /// </summary>
        private string GenerateContainerFieldInStructElement(string sourcePrefix, string targetPrefix, string fieldName, ITypeSymbol elementType, string containerType, string indent)
        {
            StringBuilder sb = new StringBuilder();
            string elementTypeName = elementType.ToDisplayString();

            sb.AppendLine($"{indent}if({sourcePrefix}.{fieldName} != null)");
            sb.AppendLine($"{indent}{{");
            sb.AppendLine($"{indent}    {targetPrefix}.{fieldName} = ObjectCache.Ensure<System.Collections.Generic.List<{elementTypeName}>>();");

            if (IsSimpleType(elementType))
            {
                // 简单类型使用 AddRange
                sb.AppendLine($"{indent}    {targetPrefix}.{fieldName}.AddRange({sourcePrefix}.{fieldName});");
            }
            else if (elementType.IsValueType)
            {
                // 结构体元素
                sb.AppendLine($"{indent}    foreach(var item in {sourcePrefix}.{fieldName})");
                sb.AppendLine($"{indent}    {{");
                sb.AppendLine($"{indent}        var tempitem = new {elementTypeName}();");
                
                var fields = _codeGenerator.GetMembersForType(elementType);
                foreach (var field in fields)
                {
                    if (field.TypeSymbol.IsValueType || field.TypeSymbol.SpecialType == SpecialType.System_String)
                    {
                        sb.AppendLine($"{indent}        tempitem.{field.Name} = item.{field.Name};");
                    }
                }
                
                sb.AppendLine($"{indent}        {targetPrefix}.{fieldName}.Add(tempitem);");
                sb.AppendLine($"{indent}    }}");
            }
            else
            {
                // 引用类型元素
                sb.AppendLine($"{indent}    foreach(var item in {sourcePrefix}.{fieldName})");
                sb.AppendLine($"{indent}    {{");
                sb.AppendLine($"{indent}        if(item != null)");
                sb.AppendLine($"{indent}        {{");
                sb.AppendLine($"{indent}            var tempitem = ObjectCache.Ensure<{elementTypeName}>();");
                
                var members = _codeGenerator.GetMembersForType(elementType);
                foreach (var member in members)
                {
                    if (member.TypeSymbol.IsValueType || member.TypeSymbol.SpecialType == SpecialType.System_String)
                    {
                        sb.AppendLine($"{indent}            tempitem.{member.Name} = item.{member.Name};");
                    }
                }
                
                sb.AppendLine($"{indent}            {targetPrefix}.{fieldName}.Add(tempitem);");
                sb.AppendLine($"{indent}        }}");
                sb.AppendLine($"{indent}    }}");
            }

            sb.AppendLine($"{indent}}}");
            return sb.ToString();
        }

        /// <summary>
        /// 生成复杂值的 Dictionary 克隆代码
        /// </summary>
        private string GenerateComplexValueDictionaryClone(string memberName, ITypeSymbol valueType, string indent)
        {
            StringBuilder sb = new StringBuilder();
            string valueTypeName = valueType.ToDisplayString();

            sb.AppendLine($"{indent}if(kvp.Value != null)");
            sb.AppendLine($"{indent}{{");

            if (valueType.IsValueType)
            {
                // 结构体
                sb.AppendLine($"{indent}    var tempvalue = new {valueTypeName}();");
                var fields = _codeGenerator.GetMembersForType(valueType);
                foreach (var field in fields)
                {
                    string fieldCode = _codeGenerator.GenerateMemberAssignment("kvp.Value", "tempvalue", field, indent + "    ");
                    sb.Append(fieldCode);
                }
            }
            else
            {
                // 引用类型
                sb.AppendLine($"{indent}    var tempvalue = ObjectCache.Ensure<{valueTypeName}>();");
                var members = _codeGenerator.GetMembersForType(valueType);
                foreach (var member in members)
                {
                    string memberCode = _codeGenerator.GenerateMemberAssignment("kvp.Value", "tempvalue", member, indent + "    ");
                    sb.Append(memberCode);
                }
            }

            sb.AppendLine($"{indent}    clone.{memberName}[kvp.Key] = tempvalue;");
            sb.AppendLine($"{indent}}}");

            return sb.ToString();
        }

        /// <summary>
        /// 生成复杂键的 Dictionary 克隆代码
        /// </summary>
        private string GenerateComplexKeyDictionaryClone(string memberName, ITypeSymbol keyType, string indent)
        {
            StringBuilder sb = new StringBuilder();
            string keyTypeName = keyType.ToDisplayString();

            sb.AppendLine($"{indent}if(kvp.Key != null)");
            sb.AppendLine($"{indent}{{");

            if (keyType.IsValueType)
            {
                // 结构体
                sb.AppendLine($"{indent}    var tempkey = new {keyTypeName}();");
                var fields = _codeGenerator.GetMembersForType(keyType);
                foreach (var field in fields)
                {
                    string fieldCode = _codeGenerator.GenerateMemberAssignment("kvp.Key", "tempkey", field, indent + "    ");
                    sb.Append(fieldCode);
                }
            }
            else
            {
                // 引用类型
                sb.AppendLine($"{indent}    var tempkey = ObjectCache.Ensure<{keyTypeName}>();");
                var members = _codeGenerator.GetMembersForType(keyType);
                foreach (var member in members)
                {
                    string memberCode = _codeGenerator.GenerateMemberAssignment("kvp.Key", "tempkey", member, indent + "    ");
                    sb.Append(memberCode);
                }
            }

            sb.AppendLine($"{indent}    clone.{memberName}[tempkey] = kvp.Value;");
            sb.AppendLine($"{indent}}}");

            return sb.ToString();
        }

        /// <summary>
        /// 生成复杂键值的 Dictionary 克隆代码
        /// </summary>
        private string GenerateComplexKeyValueDictionaryClone(string memberName, ITypeSymbol keyType, ITypeSymbol valueType, string indent)
        {
            StringBuilder sb = new StringBuilder();
            string keyTypeName = keyType.ToDisplayString();
            string valueTypeName = valueType.ToDisplayString();

            sb.AppendLine($"{indent}if(kvp.Key != null && kvp.Value != null)");
            sb.AppendLine($"{indent}{{");

            // 克隆键
            if (keyType.IsValueType)
            {
                sb.AppendLine($"{indent}    var tempkey = new {keyTypeName}();");
                var keyFields = _codeGenerator.GetMembersForType(keyType);
                foreach (var field in keyFields)
                {
                    string fieldCode = _codeGenerator.GenerateMemberAssignment("kvp.Key", "tempkey", field, indent + "    ");
                    sb.Append(fieldCode);
                }
            }
            else
            {
                sb.AppendLine($"{indent}    var tempkey = ObjectCache.Ensure<{keyTypeName}>();");
                var keyMembers = _codeGenerator.GetMembersForType(keyType);
                foreach (var member in keyMembers)
                {
                    string memberCode = _codeGenerator.GenerateMemberAssignment("kvp.Key", "tempkey", member, indent + "    ");
                    sb.Append(memberCode);
                }
            }

            // 克隆值
            if (valueType.IsValueType)
            {
                sb.AppendLine($"{indent}    var tempvalue = new {valueTypeName}();");
                var valueFields = _codeGenerator.GetMembersForType(valueType);
                foreach (var field in valueFields)
                {
                    string fieldCode = _codeGenerator.GenerateMemberAssignment("kvp.Value", "tempvalue", field, indent + "    ");
                    sb.Append(fieldCode);
                }
            }
            else
            {
                sb.AppendLine($"{indent}    var tempvalue = ObjectCache.Ensure<{valueTypeName}>();");
                var valueMembers = _codeGenerator.GetMembersForType(valueType);
                foreach (var member in valueMembers)
                {
                    string memberCode = _codeGenerator.GenerateMemberAssignment("kvp.Value", "tempvalue", member, indent + "    ");
                    sb.Append(memberCode);
                }
            }

            sb.AppendLine($"{indent}    clone.{memberName}[tempkey] = tempvalue;");
            sb.AppendLine($"{indent}}}");

            return sb.ToString();
        }

        /// <summary>
        /// 检查是否包含复杂字段
        /// </summary>
        private bool HasComplexFields(List<MemberInfo> fields)
        {
            foreach (var field in fields)
            {
                if (!field.TypeSymbol.IsValueType && field.TypeSymbol.SpecialType != SpecialType.System_String)
                {
                    return true;
                }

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
        /// 检查是否是简单类型（值类型或 string，且不包含复杂字段）
        /// </summary>
        private bool IsSimpleType(ITypeSymbol typeSymbol)
        {
            // string 是简单类型
            if (typeSymbol.SpecialType == SpecialType.System_String)
            {
                return true;
            }

            // 非值类型是复杂类型
            if (!typeSymbol.IsValueType)
            {
                return false;
            }

            // 值类型，检查是否包含复杂字段
            var fields = _codeGenerator.GetMembersForType(typeSymbol);
            foreach (var field in fields)
            {
                // 不是值类型且不是 string
                if (!field.TypeSymbol.IsValueType && field.TypeSymbol.SpecialType != SpecialType.System_String)
                {
                    return false;
                }

                // 递归检查嵌套结构体
                if (field.TypeSymbol.IsValueType && !IsSimpleType(field.TypeSymbol))
                {
                    return false;
                }
            }

            return true;
        }
    }
}
