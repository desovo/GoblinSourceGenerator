using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using SourceGenerator.Constants;
using System.Collections.Generic;
using System.Linq;

namespace SourceGenerator.Generators
{
    /// <summary>
    /// Goblin 源代码生成器 v1.0
    /// 模块化架构：
    /// - BehaviorInfoCloneGenerator: 生成 OnClone() 方法
    /// - RILClassGenerator: 生成 RIL 类和 Translator（容器深拷贝+内容哈希）
    /// - RILEventGenerator: 生成 RIL 事件处理器和事件类
    /// - TypeCloneCodeGenerator: 统一类型克隆代码生成
    /// - StructCloneHelper: 结构体克隆辅助
    /// - ContainerCloneHelper: 容器克隆辅助
    /// </summary>
    [Generator]
    public class GoblinSourceGenerator : ISourceGenerator
    {
        private BehaviorInfoCloneGenerator _cloneGenerator;
        private RILClassGenerator _rilGenerator;
        private RILEventGenerator _eventGenerator;

        public void Initialize(GeneratorInitializationContext context)
        {
            // 初始化生成器
            _cloneGenerator = new BehaviorInfoCloneGenerator();
            _rilGenerator = new RILClassGenerator();
            _eventGenerator = new RILEventGenerator();
        }

        public void Execute(GeneratorExecutionContext context)
        {
            IEnumerable<SyntaxTree> syntaxTrees = context.Compilation.SyntaxTrees;

            // 收集所有 RIL 定义和事件定义
            var allRILDefinitions = new Dictionary<string, ushort>();
            var allEventDefinitions = new Dictionary<string, ushort>();
            var allTranslators = new List<(string translatorClassName, string behaviorInfoClassName)>();
            ushort nextRILId = 100; // RIL ID 从 100 开始
            ushort nextEventId = 100; // 事件 ID 从 100 开始

            // 第一遍：收集所有 RIL 名称和事件名称
            foreach (var syntaxTree in syntaxTrees)
            {
                SyntaxNode root = syntaxTree.GetRoot();
                SemanticModel semanticModel = context.Compilation.GetSemanticModel(syntaxTree, false);

                var behaviorInfoClasses = root.DescendantNodes()
                    .OfType<ClassDeclarationSyntax>()
                    .Where(c => InheritsFromBehaviorInfo(c, semanticModel));

                foreach (var classNode in behaviorInfoClasses)
                {
                    string className = classNode.Identifier.Text;
                    var rilGroupsWithOnce = _rilGenerator.GetRILMembersByGroupWithOnce(classNode, semanticModel);
                    
                    foreach (var groupName in rilGroupsWithOnce.Keys)
                    {
                        // 使用新的命名规则生成 RIL 类名
                        string rilClassName = _rilGenerator.GenerateRILClassName(className, groupName);
                        string defineName = _rilGenerator.GetRILDefineName(rilClassName);
                        
                        if (!allRILDefinitions.ContainsKey(defineName))
                        {
                            allRILDefinitions[defineName] = nextRILId++;
                        }
                    }
                }
                
                // 收集事件定义
                var eventInterfaces = _eventGenerator.GetRILEventInterfaces(root, semanticModel);
                foreach (var interfaceInfo in eventInterfaces)
                {
                    foreach (var method in interfaceInfo.Methods)
                    {
                        // 提取事件名称：OnDamage -> DAMAGE
                        string eventName = _eventGenerator.ExtractEventNameFromMethod(method.Name);
                        string eventDefineName = $"EVENT_{eventName.ToUpper()}";
                        
                        if (!allEventDefinitions.ContainsKey(eventDefineName))
                        {
                            allEventDefinitions[eventDefineName] = nextEventId++;
                        }
                    }
                }
            }

            // 第二遍：生成代码
            string firstNamespace = null;
            foreach (var syntaxTree in syntaxTrees)
            {
                SyntaxNode root = syntaxTree.GetRoot();
                SemanticModel semanticModel = context.Compilation.GetSemanticModel(syntaxTree, false);

                var behaviorInfoClasses = root.DescendantNodes()
                    .OfType<ClassDeclarationSyntax>()
                    .Where(c => InheritsFromBehaviorInfo(c, semanticModel));

                foreach (var classNode in behaviorInfoClasses)
                {
                    string className = classNode.Identifier.Text;
                    string namespaceName = GetNamespace(classNode);
                    
                    if (firstNamespace == null)
                    {
                        firstNamespace = namespaceName;
                    }

                    // 生成 OnClone() 方法（仅对 partial 类生成）
                    string partialClassCode = _cloneGenerator.GeneratePartialClass(className, namespaceName, classNode, semanticModel);
                    if (partialClassCode != null)
                    {
                        context.AddSource($"{className}_Partial.g.cs", partialClassCode);
                    }

                    // 生成 RIL 类和 Translator（按分组生成多个）
                    var rilGroupsWithOnce = _rilGenerator.GetRILMembersByGroupWithOnce(classNode, semanticModel);
                    foreach (var group in rilGroupsWithOnce)
                    {
                        string rilGroupName = group.Key;  // 例如：Spatial, Second, AA
                        var members = group.Value.Item1;  // List<RILMemberInfo>
                        bool once = group.Value.Item2;    // bool

                        // 生成 RIL 类名：RIL_SPATIAL, RIL_TEST_AA
                        string rilClassName = _rilGenerator.GenerateRILClassName(className, rilGroupName);
                        string defineName = _rilGenerator.GetRILDefineName(rilClassName);
                        ushort rilId = allRILDefinitions[defineName];

                        // 生成 RIL 类
                        string rilClassCode = _rilGenerator.GenerateRILClass(className, rilClassName, namespaceName, members, rilId);
                        context.AddSource($"{rilClassName}.g.cs", rilClassCode);

                        // 生成 Translator 类：SpatialTranslator, TestAATranslator
                        string translatorClassName = _rilGenerator.GenerateTranslatorClassName(className, rilGroupName);
                        string translatorCode = _rilGenerator.GenerateTranslatorClass(className, translatorClassName, rilClassName, namespaceName, members, once);
                        context.AddSource($"{translatorClassName}.g.cs", translatorCode);
                        
                        // 收集 Translator 信息
                        allTranslators.Add((translatorClassName, className));
                    }
                }
            }

            // 生成 RIL_DEFINE 类（包含 RIL 和事件定义）
            if ((allRILDefinitions.Count > 0 || allEventDefinitions.Count > 0) && firstNamespace != null)
            {
                string rilDefineCode = _rilGenerator.GenerateRILDefineClass(firstNamespace, allRILDefinitions, allEventDefinitions);
                context.AddSource("RIL_DEFINE.g.cs", rilDefineCode);
            }
            
            // 生成 RILSync partial 类（只生成一次）
            if (allTranslators.Count > 0 && firstNamespace != null)
            {
                string rilSyncCode = _rilGenerator.GenerateRILSyncClass(firstNamespace, allTranslators);
                context.AddSource("RILSync_Partial.g.cs", rilSyncCode);
            }
            
            // 生成 RILEventor partial 类和 RIL_EVENT 类（为每个接口生成独立文件）
            if (firstNamespace != null)
            {
                // 收集所有 RIL_EVENT 接口
                var allEventInterfaces = new List<InterfaceInfo>();
                
                foreach (var syntaxTree in syntaxTrees)
                {
                    SyntaxNode root = syntaxTree.GetRoot();
                    SemanticModel semanticModel = context.Compilation.GetSemanticModel(syntaxTree, false);
                    
                    var eventInterfaces = _eventGenerator.GetRILEventInterfaces(root, semanticModel);
                    allEventInterfaces.AddRange(eventInterfaces);
                }
                
                // 为每个接口生成独立的 RILEventor partial 类
                foreach (var interfaceInfo in allEventInterfaces)
                {
                    // 提取事件名称：IDamageEvent -> Damage
                    string eventName = _eventGenerator.ExtractEventName(interfaceInfo.Name);
                    
                    // 生成 RILEventor partial 类：RILEventor_Damage_Partial.g.cs
                    string fileName = $"RILEventor_{eventName}_Partial.g.cs";
                    string eventorCode = _eventGenerator.GenerateRILEventorPartialClass(firstNamespace, interfaceInfo);
                    context.AddSource(fileName, eventorCode);
                    
                    // 为接口的每个方法生成 RIL_EVENT 类
                    foreach (var method in interfaceInfo.Methods)
                    {
                        string methodEventName = _eventGenerator.ExtractEventNameFromMethod(method.Name);
                        string eventDefineName = $"EVENT_{methodEventName.ToUpper()}";
                        ushort eventId = allEventDefinitions[eventDefineName];
                        
                        // 生成 RIL_EVENT 类：RIL_EVENT_DAMAGE.g.cs
                        string eventClassName = $"RIL_EVENT_{methodEventName.ToUpper()}";
                        string eventClassCode = _eventGenerator.GenerateRILEventClass(firstNamespace, method, eventId);
                        context.AddSource($"{eventClassName}.g.cs", eventClassCode);
                    }
                }
            }
        }

        /// <summary>
        /// 检查类是否继承自 BehaviorInfo
        /// </summary>
        private bool InheritsFromBehaviorInfo(ClassDeclarationSyntax classNode, SemanticModel semanticModel)
        {
            if (classNode.BaseList == null)
                return false;

            var classSymbol = semanticModel.GetDeclaredSymbol(classNode) as INamedTypeSymbol;
            if (classSymbol == null)
                return false;

            var baseType = classSymbol.BaseType;
            while (baseType != null)
            {
                if (baseType.Name == CodeGenConstants.BehaviorInfoBaseType)
                    return true;
                baseType = baseType.BaseType;
            }

            return false;
        }

        /// <summary>
        /// 获取命名空间
        /// </summary>
        private string GetNamespace(ClassDeclarationSyntax classNode)
        {
            var namespaceNode = classNode.Ancestors().OfType<NamespaceDeclarationSyntax>().FirstOrDefault();
            return namespaceNode != null ? namespaceNode.Name.ToString() : "GlobalNamespace";
        }
    }
}
