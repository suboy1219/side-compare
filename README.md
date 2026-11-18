# SideCompare

Windows 下的双栏目录对比工具，交互参考 Beyond Compare 的「文件夹比较」视图：左边一个目录，右边一个目录，递归扫描后逐行对齐展示，先专注把「比较」做快、做准。

![模式](https://img.shields.io/badge/platform-Windows-2563EB) ![.NET](https://img.shields.io/badge/.NET-10-512BD4) ![UI](https://img.shields.io/badge/UI-WPF-0B5CAD)

## 为什么选 C# + WPF

- 原生 Windows 控件，启动快、内存占用低，不需要 Electron/浏览器壳。
- `ListBox` 自带 UI 虚拟化，几万行目录列表仍能顺滑滚动。
- 能与 Win32 文件 API、并行 I/O 直接配合，逐字节比较没有跨进程开销。
- 单文件发布后是一个 exe，目标机器不需要额外安装 .NET。

差分算法使用 Myers O(ND) + 线性空间 bisection；先把每一行映射成整数 ID，再做整数序列比较，避免逐行字符串比较。行内再做词级/字符级细分，中文按单字切分。

## 已实现

- 左右目录递归扫描，按名称配对，逐行对齐显示。
- 文件夹优先排列；可展开/折叠，展开状态在刷新后保留。
- 四种状态：相同、内容不同、仅左侧存在、仅右侧存在。
- 「只看差异」过滤相同项。
- 比对类型：内置「全部文件 / 代码与文本」，可把当前规则保存为命名自定义类型，支持覆盖、删除和下拉切换。
- 自动跳过版本库与构建缓存目录：`.svn`、`_svn`、`.git`、`.hg`、`.bzr`、`CVS`、`Library`（Unity 缓存）。
- 所有大小相同的非空文件都读取内容逐字节确认，不依赖修改时间。
- 交换左右两侧、展开全部、折叠全部。
- 双击两侧都存在的文件，打开行级对比窗口：
  - 左右行号对齐；
  - 行内词级高亮；
  - 忽略空白、忽略大小写；
  - F7 / Shift+F7 跳转差异；
  - 支持 UTF-8（含 BOM）、UTF-16、GB18030 等编码探测。
- 支持路径输入与拖入目录。
- 记住上次左右目录、窗口大小和开关状态。
- 状态栏显示左独有、右独有、内容不同、相同、耗时和读取失败数。

## 颜色含义

| 显示 | 含义 |
| --- | --- |
| 红色 | 仅左侧存在 |
| 绿色 | 仅右侧存在 |
| 琥珀色 | 两侧都有，但大小或内容不同 |
| 斜线填充 | 该行在另一侧没有对应项 |

## 比较规则

1. 先跳过版本库与构建缓存目录（`.svn`、`_svn`、`.git`、`.hg`、`.bzr`、`CVS`、`Library`），不枚举、不递归、不计数。
2. 再按「比对类型」白名单过滤文件，不匹配的文件不扫描、不显示、不计数。
3. 目录和文件按名称配对，大小写不敏感（Windows 语义）。
4. 同一层中文件夹排在文件前面。
5. 文件大小不同，直接判定为「内容不同」。
6. 大小相同：
   - 一律流式逐字节比较，只有全部字节相同才判为「相同」；
   - 修改时间不参与判定，因此「同大小 + 同时间 + 内容被改」也能查出来。
7. 0 字节文件视为相同。
8. 文件夹状态由子项汇总：任一子项不同，文件夹即标记为不同。
9. 内容比较使用并行 I/O，最大并行度为 `min(CPU 核数 / 2, 8)`。

## 文件类型过滤

顶部「比对类型」的规则是分号分隔的后缀白名单，内置「代码与文本」的默认值：

```text
*.cs;*.lua;*.js;*.ts;*.tsx;*.jsx;*.vue;*.json;*.xml;*.txt;*.md;*.h;*.hpp;*.c;*.cc;*.cpp;*.hlsl;*.shader;*.cginc;*.uss;*.uxml;*.asmdef;*.yaml;*.yml;*.ini;*.cfg;*.conf;*.csv;*.sql;*.py;*.java;*.go;*.rs;*.php;*.bat;*.cmd;*.ps1;*.sh;*.html;*.css;*.scss;*.less
```

- 大小写不敏感，`*.cs`、`.cs`、`cs` 三种写法等价。
- 填 `*` 或清空表示比对全部文件；点「全部」按钮会直接填入 `*`。
- 不在白名单里的文件（如 `.meta`、`.svn-base`、`.png`、`.mp3`、`.dll`）完全跳过。
- 版本库目录与 Unity `Library` 不参与比对，即使填 `*` 也不会进入 `.svn` / `.git` / `Library`；把这类目录本身作为根目录时仍可正常比较。
- 某个目录下的文件全部被过滤时，该目录也不显示。
- 修改后按 `Enter` 或 `F5` 重新比较。

### 自定义比对类型

「比对类型」下拉框列出内置类型和已保存的自定义类型。直接修改右侧规则时，下拉框会切换为「自定义」；点「保存…」输入名称，即可把当前规则保存为可复用的类型。

- 选中自定义类型后，修改规则再点「保存…」并用同名保存，会覆盖原类型。
- 点「删除」可删除当前选择的自定义类型；内置类型不可删除。
- 类型名称不能与内置类型或「自定义」重名。
- 自定义类型和上次选择保存在 `%APPDATA%\SideCompare\settings.json`，重启后仍可使用。

## 快捷键

目录窗口：

| 快捷键 | 功能 |
| --- | --- |
| `F5` | 重新比较 |
| `Ctrl+1` | 选择左侧目录 |
| `Ctrl+2` | 选择右侧目录 |
| `Ctrl+Shift+S` | 交换两侧 |
| `Enter` | 打开文件 / 展开文件夹 |
| `Space` | 展开或折叠文件夹 |
| `→` | 展开文件夹 |
| `←` | 折叠文件夹 / 回到父目录 |

文件对比窗口：

| 快捷键 | 功能 |
| --- | --- |
| `F5` | 重新比较 |
| `F7` | 下一处差异 |
| `Shift+F7` | 上一处差异 |
| `Alt+↓` / `Alt+↑` | 下一处 / 上一处差异 |
| `Ctrl+1` / `Ctrl+2` | 选择左侧 / 右侧文件 |
| `Ctrl+Shift+S` | 交换两侧 |

## 运行

直接运行发布产物：

```powershell
.\publish\SideCompare.exe
```

启动后分别选择左右目录，点「比较」即可。也可以用命令行直接传入两个目录：

```powershell
.\publish\SideCompare.exe D:\path\left D:\path\right
```

传入两个文件则会直接打开文件对比窗口：

```powershell
.\publish\SideCompare.exe .\samples\OrderService.left.cs .\samples\OrderService.right.cs
```

仓库内置了演示目录 `samples/demo-left` 和 `samples/demo-right`，预期结果为：

```
左独有 2 · 右独有 2 · 内容不同 2 · 相同 4
```

## 构建与测试

环境要求：Windows + .NET SDK 10。

```powershell
dotnet build .\SideCompare.slnx -c Release
dotnet run --project .\tests\DiffTests\DiffTests.csproj -c Release
```

测试覆盖增删改、空文件、无尾换行、忽略空白/大小写、词级与中文差分、随机文件、重复行、4 万行性能、GBK 编码探测，以及目录状态、内容判定规则、类型不匹配、大小写不敏感配对等场景。

发布单文件版本：

```powershell
dotnet publish .\src\SideCompare\SideCompare.csproj `
  -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -o .\publish
```

## 项目结构

```text
side-compare/
├─ src/SideCompare/
│  ├─ Diff/                 行级/词级差分、编码探测
│  ├─ Directories/          目录扫描、配对、逐字节比较
│  ├─ ViewModels/           目录与文件对比视图模型
│  ├─ MainWindow.xaml       目录双栏主界面
│  └─ FileCompareWindow.xaml 文件对比子窗口
├─ tests/DiffTests/         差分与目录比较回归测试
├─ samples/                 演示文件与演示目录
├─ publish/                 发布产物
└─ SideCompare.slnx
```

## 已知限制

- 二进制文件只判断相同/不同，暂不提供十六进制内容视图。
- 单文件内容对比上限为 256 MB，超过会给出提示。
- 符号链接、目录联接等 reparse point 不递归，避免循环。
- 为保证准确，所有同大小文件都会被完整读取；目录越大，首次比较耗时越长。
- 暂未实现复制到另一侧、目录同步、三方对比、规则过滤等功能。
