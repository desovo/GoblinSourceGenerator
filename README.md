# Goblin 源代码生成器 v1.0

基于 Roslyn 的 C# 源代码生成器，自动为 BehaviorInfo 类生成深拷贝和 RIL 系统相关代码。

**目标框架**: .NET Standard 2.0  
**C# 版本**: 13.0  
**Roslyn 版本**: 3.8  

---

## 核心功能

✅ **自动深拷贝** - 支持所有类型（值类型、引用类型、容器、数组）  
✅ **RIL 系统** - 自动生成 RIL 类、Translator、RIL_DEFINE、RILSync  
✅ **RIL 事件系统** - 自动生成事件类和 RILEventor  
✅ **对象池优化** - 使用 ObjectCache/RILCache 避免 GC  
✅ **类型安全** - 编译时和运行时检查  

---

## 快速开始

### 1. 安装

在项目的 `.csproj` 文件中添加：

```xml
<ItemGroup>
  <Analyzer Include="path\to\SourceGenerator.dll" />
</ItemGroup>
```

### 2. 定义 BehaviorInfo

```csharp
public partial class PlayerInfo : BehaviorInfo
{
    // 普通属性（不同步）
    public int Id { get; set; }
    public string Name { get; set; }
    
    // RIL 属性（网络同步）
    [RIL]
    public UnityEngine.Vector3 Position { get; set; }
    
    [RIL]
    public int Health { get; set; }
    
    [RIL]
    public List<int> Items { get; set; }
}
```

### 3. 定义事件接口

```csharp
[RIL_EVENT]
public interface IDamageEvent
{
    void OnDamage(ulong from, ulong to, bool crit, int damage);
}
```

### 4. 使用

```csharp
// 深拷贝
var clone = playerInfo.Clone();

// 触发事件（自动网络同步）
rilEventor.OnDamage(playerId, enemyId, true, 100);
```

---

## 生成的文件

| 文件 | 说明 |
|------|------|
| `PlayerInfo_Partial.g.cs` | OnClone 方法 |
| `RIL_PLAYER.g.cs` | RIL 类 |
| `PlayerTranslator.g.cs` | Translator 类 |
| `RIL_DEFINE.g.cs` | ID 定义 |
| `RILSync_Partial.g.cs` | 自动注册 |
| `RILEventor_XXX_Partial.g.cs` | 事件接口实现 |
| `RIL_EVENT_XXX.g.cs` | 事件类 |

---

## 高级功能

### 多分组支持

```csharp
public partial class PlayerInfo : BehaviorInfo
{
    [RIL]  // 默认分组
    public int Health { get; set; }
    
    [RIL("Stats")]  // Stats 分组
    public int Level { get; set; }
    
    [RIL("Config", true)]  // Config 分组，只同步一次
    public int MaxHealth { get; set; }
}
```

生成：
- `RIL_PLAYER.g.cs` - 默认分组
- `RIL_PLAYER_STATS.g.cs` - Stats 分组
- `RIL_PLAYER_CONFIG.g.cs` - Config 分组

### 支持的类型

#### 基础类型
- 值类型：`int`, `float`, `bool`, `char`, `byte`, `long`, `ulong` 等
- `string`
- `System.Guid`, `System.DateTime`, `System.TimeSpan`

#### Unity 类型
- `UnityEngine.Vector2`, `Vector3`, `Vector4`
- `UnityEngine.Quaternion`
- `UnityEngine.Color`, `Color32`

#### System.Numerics 类型
- `System.Numerics.Vector2`, `Vector3`, `Vector4`
- `System.Numerics.Quaternion`

#### 自定义值类型
- `Kowtow.Math.FP`, `FPVector2`, `FPVector3`, `FPVector4`
- `Kowtow.Math.IntVector2`, `IntVector3`
- `Kowtow.Math.FPQuaternion`

#### 容器类型
- `List<T>`, `Dictionary<K,V>`, `HashSet<T>`
- `Queue<T>`, `Stack<T>`

#### 数组
- 一维数组：`int[]`, `string[]` 等

---

## 事件系统

### 允许的参数类型

RIL 事件只允许以下类型作为参数（避免 GC）:

✅ 基础值类型：`int`, `float`, `bool` 等  
✅ `string`  
✅ Unity 向量：`Vector2`, `Vector3` 等  
✅ System.Numerics 向量  
✅ Kowtow.Math 自定义类型  

❌ 自定义结构体（即使是纯值类型）  
❌ 容器类型  
❌ 引用类型  

### 示例

```csharp
// ✅ 正确
[RIL_EVENT]
public interface ICombatEvent
{
    void OnDamage(ulong from, ulong to, int damage);
    void OnMove(ulong entityId, UnityEngine.Vector3 position);
    void OnChat(int senderId, string message);
}

// ❌ 错误
[RIL_EVENT]
public interface IBadEvent
{
    void OnBad(List<int> items);  // 错误：容器类型
    void OnWrong(PlayerInfo info);  // 错误：引用类型
}
```

---

## 命名空间配置

在 `CodeGenConstants.cs` 中配置：

```csharp
public static class Namespaces
{
    // 是否使用原始命名空间
    public const bool UseOriginalNamespace = false;
    
    // 各组件的命名空间
    public const string RILClass = "Goblin.Gameplay.Logic.RIL";
    public const string RILEvent = "Goblin.Gameplay.Logic.RIL.EVENT";
    public const string RILEventor = "Goblin.Gameplay.Logic.Behaviors.Sa";
    public const string Translator = "Goblin.Gameplay.Logic.Translators";
    public const string RILDefine = "Goblin.Gameplay.Logic.Common.Defines";
}
```

---

## 性能优化

### 对象池

生成的代码自动使用对象池：

```csharp
// 获取对象
var obj = ObjectCache.Ensure<T>();

// 获取容器
var list = RILCache.Ensure<List<T>>();

// 使用完后返回池
ObjectCache.Set(obj);
RILCache.Set(list);
```

### 容器内容哈希

Translator 自动计算容器内容哈希，只在内容变化时同步：

```csharp
protected override int OnCalcHashCode(PlayerInfo info)
{
    unchecked
    {
        int hash = 17;
        hash = hash * 31 + info.Health.GetHashCode();
        
        // 容器内容哈希
        if (info.Items != null)
        {
            foreach(var item in info.Items)
            {
                hash = hash * 31 + item.GetHashCode();
            }
        }
        
        return hash;
    }
}
```

### Once 参数

配置数据只同步一次：

```csharp
[RIL("Config", true)]  // once = true
public int MaxHealth { get; set; }
```

---

## 项目结构

```
SourceGenerator/
├── GoblinSourceGenerator.cs           (主生成器)
├── Constants/
│   └── CodeGenConstants.cs            (常量定义)
└── Generators/
    ├── BehaviorInfoCloneGenerator.cs  (深拷贝生成)
    ├── TypeCloneCodeGenerator.cs      (类型克隆)
    ├── StructCloneHelper.cs           (结构体辅助)
    ├── ContainerCloneHelper.cs        (容器辅助)
    ├── RILClassGenerator.cs           (RIL 系统生成)
    └── RILEventGenerator.cs           (事件系统生成)
```

---

## Unity 使用指南

### 1. 复制 DLL

将生成的 `SourceGenerator.dll` 复制到 Unity 项目：

```
YourUnityProject/
└── Assets/
    └── Plugins/
        └── SourceGenerator/
            └── SourceGenerator.dll
```

### 2. 配置 .csproj

编辑 Unity 生成的 `.csproj` 文件（如 `Assembly-CSharp.csproj`）：

```xml
<ItemGroup>
  <Analyzer Include="Assets\Plugins\SourceGenerator\SourceGenerator.dll" />
</ItemGroup>
```

### 3. 刷新生成器

修改生成器后，需要刷新 Unity 的 Roslyn 缓存：

```powershell
# 关闭 Unity 和 Visual Studio
# 删除缓存
Remove-Item -Path "Temp" -Recurse -Force
Remove-Item -Path "Library\Bee" -Recurse -Force

# 重新打开 Unity
```

---

## 故障排除

### 生成器不工作

1. 检查 `.csproj` 是否正确添加 `<Analyzer>`
2. 清理并重新生成项目
3. 检查 Roslyn 版本（需要 3.8+）
4. 删除 `bin` 和 `obj` 文件夹

### 编译错误

1. 检查命名空间配置
2. 确保所有依赖类型可访问
3. 检查 partial 类定义是否正确

### Unity 缓存问题

删除以下文件夹后重启 Unity：
- `Temp/`
- `Library/Bee/`
- `Library/ScriptAssemblies/`

---

## 技术细节

### Roslyn 版本

- **目标**: Roslyn 3.8 (适配 Unity 2021.2+)
- **语言**: C# 13.0
- **框架**: .NET Standard 2.0

### 生成流程

```
源代码
  ↓
检测 BehaviorInfo / [RIL] / [RIL_EVENT]
  ↓
分析类型和成员
  ↓
生成代码
  ↓
添加到编译
```

### 命名规则

| 输入 | 输出 |
|------|------|
| `PlayerInfo` | `RIL_PLAYER` |
| `PlayerInfo` + "Stats" | `RIL_PLAYER_STATS` |
| `IDamageEvent` | `RILEventor_Damage` |
| `OnDamage` | `RIL_EVENT_DAMAGE` |

---

## 版本历史

### v1.0 (2025-12-30)

- ✅ 完整的深拷贝系统
- ✅ RIL 多分组支持
- ✅ RIL 事件系统
- ✅ 对象池优化
- ✅ 容器内容哈希
- ✅ 命名空间自动引用
- ✅ string 类型支持
- ✅ 模块化架构
- ✅ 统一常量管理

---

## 许可证

MIT License

---

**项目**: Goblin 源代码生成器  
**版本**: v1.0  
**最后更新**: 2025-12-30  

🎉 **享受自动化代码生成的便利！**
