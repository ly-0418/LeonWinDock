# LeonWinDock Git 基线建立报告

- 项目：LeonWinDock
- 仓库路径：`D:\MyProjects\LeonWinDock`
- 报告日期：2026-11-25
- 任务范围：将阶段三点二完成后的项目状态纳入 Git，建立可追溯、可对比、可回退的开发基线；不开发新功能，不修改代码、测试、动画、依赖或系统设置。
- 结论摘要：**Git 基线通过**。基线提交为 `7507aaa2416a5781b2c2d650d6eda9b4f5aa8997`，原提交 `165d25b` 完整保留；源码、测试、文档、资源和项目配置已纳入，工作区在基线提交后干净；未配置远程仓库，未执行 `git push`。

## 1. 仓库基本状态

### 1.1 基线与历史

| 项目 | 结果 |
|---|---|
| 当前分支 | `main`（唯一本地分支，无其他分支、无标签） |
| 原始 HEAD | `165d25b49bbe2f1190fc288a6b2be0953558806b`（短哈希 `165d25b`） |
| 原始提交标题 | `chore: 初始化仓库并导入项目规则与 AI 开发助手配置包` |
| 新基线提交 | `7507aaa2416a5781b2c2d650d6eda9b4f5aa8997`（短哈希 `7507aaa`） |
| 新基线提交标题 | `chore: establish stage 3.2 development baseline` |
| 基线提交时间 | 2026-11-25 17:58:01 +0800 |
| 提交历史 | 基线提交时共 2 条提交：`165d25b` → `7507aaa`；报告归档后为 3 条，第 3 条仅含本报告。`165d25b` 仍是 `HEAD` 的祖先（`git merge-base --is-ancestor` 返回 0） |
| 远程仓库 | 无；`git remote -v` 输出为空 |
| 是否执行 `git push` | 否 |
| 基线提交后工作区 | `git status --short --branch` 输出 `## main`，无未跟踪或未提交变更 |
| 基线提交时跟踪文件总数 | 127 个（报告归档后 128 个） |

**历史保留说明**：本次没有执行 `git reset`、`git clean`、`git stash`、`git rebase`、`git commit --amend`，没有删除 `.git` 或重新初始化仓库；原初始提交及其内容保持不变。检查开始时 HEAD 仍是 `165d25b`，与阶段三点二报告的记录一致，没有出现需要恢复或说明的额外提交。

### 1.2 仓库配置说明

- 本机 Git 已配置提交身份，提交成功；本次未修改任何全局或仓库级 Git 身份配置。
- 仓库配置 `core.autocrlf=true`。`git add` 对部分文本文件提示“LF 将在下次 Git 处理时转换为 CRLF”，这是 Git 的换行规范化行为，未改变文件内容或项目行为；基线提交后工作区仍为干净状态。
- 仓库没有 `.gitattributes`，本次未新增；换行策略维持现有 Git 配置。

### 1.3 阶段三点二质量状态（引自阶段三点二报告，本轮未重跑）

阶段三点二报告 `docs/LeonWinDock阶段三点二修复报告.md` 记录的最终验证结果为：Debug、Release 测试均为 118 passed / 0 failed / 0 skipped；17 个 `[DesktopFact]` 桌面集成测试在真实桌面会话中执行；Release reverse 长帧为 0/0/0，P95 为 6.61～6.64 ms。

本轮任务是纯 Git 基线整理，没有重新执行构建或测试，也没有修改任何会影响上述结果的代码、测试、动画、依赖或 SDK 版本。因此上述数字只作为阶段三点二已完成状态的记录，不代表本轮重新验证。

## 2. 文件检查结果

### 2.1 实际项目结构

仓库根目录实际存在：

```text
LeonWinDock/
├── .gitignore
├── AGENTS.md
├── Directory.Build.props
├── Directory.Packages.props
├── global.json
├── LeonWinDock.sln
├── LeonWinDock_Doubao_AI_Kit/
├── src/
├── tests/
├── resources/
├── docs/
└── .vs/、各项目 bin/obj（生成物，已忽略）
```

项目数量以磁盘实际内容为准：

- `src/` 下 8 个项目：`LeonWinDock.Controls`、`LeonWinDock.Core`、`LeonWinDock.Dock`、`LeonWinDock.Platform.Windows`、`LeonWinDock.Settings`、`LeonWinDock.Shell`、`LeonWinDock.Themes`、`LeonWinDock.TopBar`。
- `tests/` 下 4 个项目：`LeonWinDock.Core.Tests`、`LeonWinDock.Dock.Tests`、`LeonWinDock.Platform.Windows.IntegrationTests`、`LeonWinDock.Platform.Windows.Tests`。
- 共 12 个 `.csproj`；`LeonWinDock.sln` 中 12 个项目条目与实际项目一一对应。

### 2.2 纳入 Git 的文件分类

| 分类 | 实际数量 | 是否纳入 | 说明 |
|---|---:|---|---|
| `src/` 源代码、XAML 与项目内资源 | 75 | 是 | 49 个 `.cs`、8 个 `.csproj`、3 个 `.xaml`；另有 9 个应用图标/图片（8 个 `.png`、1 个 `.ico`）、3 个 `.pubxml`、1 个 `launchSettings.json`、1 个 `app.manifest`、1 个 `Package.appxmanifest` |
| `tests/` 测试代码 | 21 | 是 | 17 个 `.cs`、4 个 `.csproj`；含阶段三点二新增的输入路由、交接和时间线测试 |
| `docs/` 正式文档 | 11 | 是 | 8 个 `.md`、3 个 `.docx`；含阶段二、阶段二测试修正、阶段三、阶段三点一、阶段三点二报告，以及工具链、开发环境、项目初始化报告 |
| `resources/` 正式资源目录 | 1 | 是 | 当前为 `README.md`，说明图标、位图、字体和打包素材的存放约定；应用图标/图片实际位于 `src/LeonWinDock.Settings/Assets/`，已一并纳入 |
| 根目录项目配置 | 4 | 是 | `Directory.Build.props`、`Directory.Packages.props`、`global.json`、`LeonWinDock.sln` |
| `.gitignore` | 1（修改） | 是 | 在保留原规则的基础上补充 `TestResults/` 与 `*.temp` |
| 既有已跟踪文件（未改动） | 14 | 已在库 | 根 `AGENTS.md` 1 个 + `LeonWinDock_Doubao_AI_Kit/` 13 个（配置包说明、MCP 模板和 8 个 Skill） |
| 构建/IDE 生成物 | 2,882 个文件（约 936.34 MB） | 否 | 位于 `.vs/` 和 24 个 `src/*/bin|obj`、`tests/*/bin|obj` 目录；全部被 `.gitignore` 排除 |
| 敏感文件 | 0 | 否 | 文件名与内容扫描均未发现凭据类文件 |
| 无法判断归属的文件 | 0 | 否 | 未发现需要暂停确认的文件 |

项目配置合计 16 个：4 个根目录配置 + 12 个 `.csproj`（其中 8 个在 `src/`、4 个在 `tests/`，不重复计入总数）。`.gitignore` 与既有 `AGENTS.md`、`LeonWinDock_Doubao_AI_Kit/` 不在 112 个新增文件内；任务开始时它们已是受跟踪文件，本次仅 `.gitignore` 有最小增量修改。

### 2.3 提交前数量汇总

| 项目 | 数量 |
|---|---:|
| 当前已跟踪文件（任务开始时） | 15 |
| 当前未跟踪正式文件 | 112 |
| 准备新增到 Git 的文件 | 112 |
| 准备修改的文件 | 1（`.gitignore`） |
| 准备排除的生成物 | 2,882 个文件（25 个被忽略目录） |
| 被 `.gitignore` 排除的正式项目文件 | 0 |
| 发现敏感文件 | 0 |
| 无法判断是否应提交的文件 | 0 |
| 基线提交时跟踪文件总数 | 127（报告归档后 128） |

### 2.4 大文件与异常检查

- 未发现超过 50 MB 的文件。
- 最大文件为 `src/LeonWinDock.Settings/Assets/AppIcon.ico`，370,070 字节（约 0.35 MB）。
- 112 个新增文件合计约 0.99 MB；基线提交共 10,703 行插入。
- 未发现 `bin/`、`obj/`、`.vs/`、`TestResults/` 被暂存。
- 未发现仓库内临时日志、临时截图、性能中间数据或与项目无关的临时脚本。既有性能探针工具位于仓库外的 `C:\Users\10704\AppData\Local\Temp\LeonDockProbe\`，未进入仓库，也未在本次任务中删除。
- 阶段三点二报告实际大小为 52,208 字节，已包含在基线提交中。

## 3. `.gitignore` 检查

### 3.1 原规则

原 `.gitignore` 已覆盖以下类别：

- 构建产物：`bin/`、`obj/`、`out/`、`artifacts/`
- Visual Studio / VS Code：`.vs/`、`*.user`、`*.suo`、`*.userosscache`、`*.sln.docstates`、`.vscode/`、`*.code-workspace`
- WinUI 3 / XAML 生成文件：`Generated Files/`
- NuGet：`packages/`、`*.nupkg`、`*.snupkg`
- 日志与临时文件：`*.log`、`*.tmp`、`*.bak`、`Thumbs.db`、`.DS_Store`
- 本地配置与密钥：`*.local.json`、`.env`、`.env.*`、`*.pfx`、`*.snk`

原规则对本次仓库的主要生成物已经足够；`.vs/`、所有 `bin/`、`obj/` 均被正确忽略。原规则没有 `TestResults/` 和 `*.temp` 的显式条目，本次仅做最小增量补充。

### 3.2 本次修改

```diff
@@
 # 构建产物
 bin/
 obj/
 out/
 artifacts/

+# 测试输出
+TestResults/
+
 # Visual Studio / VS Code
 .vs/
@@
 # 日志与临时文件
 *.log
 *.tmp
+*.temp
 *.bak
```

修改原则：

- 保留全部原规则，没有覆盖或重写 `.gitignore`。
- 没有新增忽略 `src/`、`tests/`、`docs/`、`resources/` 的规则。
- 没有新增忽略所有 `.json` 或 `.md` 的规则。
- 没有为了让工作区显得干净而忽略正式项目文件。
- 未额外加入 `*.pem`、`*.key` 等密钥类扩展名规则，避免在没有实际文件的情况下扩大忽略范围；本次改为对文件名和内容做人工扫描，结果见第 4 节。

### 3.3 是否误忽略正式文件

验证结果：

- 对 `docs/LeonWinDock阶段三点二修复报告.md`、`resources/README.md`、`src/LeonWinDock.Dock/DockModule.cs`、`tests/LeonWinDock.Dock.Tests/DockInputHandoffTests.cs`、`Directory.Build.props`、`LeonWinDock.sln` 执行 `git check-ignore -v`，全部无输出（退出码 1），即均未被忽略。
- `git status --ignored=matching` 仅列出 `.vs/` 和 24 个 `bin/obj` 目录，共 25 个被忽略目录。
- 没有正式项目文件被 `.gitignore` 排除；无需为纳入正式文件而调整忽略规则。

## 4. 安全检查

### 4.1 文件名扫描

对仓库内除 `.git`、`bin`、`obj`、`.vs` 之外的路径做了递归文件名检查，匹配以下高风险名称与扩展名：

- 证书/密钥文件：`.pfx`、`.p12`、`.pem`、`.key`、`.snk`、`.jks`、`.keystore`、`.kdbx`
- SSH 私钥：`id_rsa`、`id_ed25519`、`id_dsa`
- 本地秘密配置：`.env`、`.env.*`、`*.local.json`
- 凭据目录：`secrets`、`credentials`

结果：**0 个命中**。

### 4.2 内容扫描

对 115 个文本文件（基线提交前 127 个候选文件扣除 12 个二进制文件）以及 3 个 `.docx` 的 `word/document.xml` 进行了内容级扫描。扫描类别包括：

- 密码字段与密码赋值
- 通用秘密字段与客户端秘密字段
- API 密钥字段
- 访问令牌、刷新令牌、认证令牌、长 Bearer 值
- 私钥头与 SSH 私钥标识
- 云服务访问密钥、代码托管平台令牌、常见 API 密钥前缀
- 数据库连接字符串

结果：**0 个命中**；未打印或记录任何真实凭据值。

### 4.3 重点文件确认

| 文件 | 检查结论 |
|---|---|
| `LeonWinDock_Doubao_AI_Kit/mcp/mcp-config-template.json` | 明确标注为模板；端点为空白，认证说明为“由豆包连接器授权流程或服务商文档确定”；不含真实令牌或密钥 |
| `src/LeonWinDock.Settings/Properties/launchSettings.json` | 仅包含 `MsixPackage` / `Project` 两种启动配置，无环境变量或凭据 |
| `src/LeonWinDock.Settings/Package.appxmanifest` | 仅包含开发用占位包标识和 `CN=LeonWinDock-Dev` 发布者信息，不含证书或私钥 |
| `src/LeonWinDock.Settings/Assets/` | 8 个 `.png` 与 1 个 `.ico`，均为设置中心应用图标/图片资源，不是个人照片或外部下载素材 |
| `docs/*.docx` | 3 个既有正式报告，已扫描文档正文 XML，未发现凭据类内容 |

### 4.4 安全结论

- 未发现 API Key、Access Token、密码、SSH 私钥、证书私钥、云服务密钥或真实数据库连接字符串。
- 未发现个人电脑专用配置或与项目交付无关的个人文件。
- 没有因安全问题暂停提交，也没有删除或改写任何用户文件。
- 仍需人工关注的内容：无。密钥类扩展名未加入 `.gitignore`，但当前不存在相应文件；未来如出现，应在提交前按用途和内容单独确认。

## 5. 基线提交信息

### 5.1 完整哈希与提交内容

| 项目 | 内容 |
|---|---|
| 完整提交哈希 | `7507aaa2416a5781b2c2d650d6eda9b4f5aa8997` |
| 短哈希 | `7507aaa` |
| 提交标题 | `chore: establish stage 3.2 development baseline` |
| 提交说明 | 建立 LeonWinDock 阶段三点二完成后的 Git 开发基线，纳入当前确认的源码、测试、文档、资源和项目配置。 |
| 变更文件数 | 113 个（112 个新增，1 个修改） |
| 行数统计 | 10,703 行插入，0 行删除 |
| 二进制文件 | 12 个（3 个 `.docx`、8 个 `.png`、1 个 `.ico`） |
| 基线提交时跟踪文件总数 | 127 个（报告归档后 128 个） |

### 5.2 提交文件分类统计

| 分类 | 数量 | 变更类型 |
|---|---:|---|
| `src/` | 75 | 新增 |
| `tests/` | 21 | 新增 |
| `docs/` | 11 | 新增 |
| `resources/` | 1 | 新增 |
| 根目录项目配置 | 4 | 新增 |
| `.gitignore` | 1 | 修改（新增 4 行） |
| **合计** | **113** | **112 新增 + 1 修改** |

### 5.3 提交方式

- 使用明确路径暂存：`.gitignore`、`src/`、`tests/`、`docs/`、`resources/`、`Directory.Build.props`、`Directory.Packages.props`、`global.json`、`LeonWinDock.sln`。
- 未使用 `git add -A`。
- 未暂存 `bin/`、`obj/`、`.vs/`、`TestResults/`、临时日志、个人配置或敏感文件。
- 提交前检查了 `git status --short`、`git diff --cached --stat`、`git diff --cached --check`、`git diff --cached --name-status`。
- 只创建本地提交，未配置或修改远程仓库，未执行 `git push`。

### 5.4 报告归档说明

基线提交必须先于本报告生成，因此本报告不可能包含自身的提交哈希。为避免基线提交后留下未跟踪文件，本报告在生成后通过一个**仅包含本报告**的补充提交归档，标题为：

```text
docs: add Git baseline establishment report
```

该补充提交不修改任何代码、测试、资源或既有文档，只新增本报告；其哈希不在本报告中记录，以避免自引用。功能基线仍为 `7507aaa`。

## 6. 提交后验证

### 6.1 基线提交后的 Git 结果（报告归档前）

```text
$ git status --short --branch
## main

$ git log --oneline --decorate -5
7507aaa (HEAD -> main) chore: establish stage 3.2 development baseline
165d25b chore: 初始化仓库并导入项目规则与 AI 开发助手配置包

$ git rev-parse HEAD
7507aaa2416a5781b2c2d650d6eda9b4f5aa8997

$ git show --stat --oneline HEAD
7507aaa chore: establish stage 3.2 development baseline
 ... 113 files changed, 10703 insertions(+)

$ git remote -v
（无输出）
```

验证结论：

- 新提交确实创建成功，位于 `main` 分支。
- 原 `165d25b` 仍在历史中，且为 `7507aaa` 的祖先；基线提交时历史共 2 条，报告归档后为 3 条（第 3 条仅含本报告）。
- 基线提交包含阶段三点二完成后的源码、测试、文档（含阶段三点二报告）、资源和项目配置。
- 未包含临时文件、构建产物或敏感文件。
- 基线提交后工作区干净，没有未提交的项目修改，没有遗留未跟踪文件。
- 未执行远程推送；仓库没有配置远程地址。

### 6.2 提交检查提示

`git diff HEAD^ HEAD --check` 返回退出码 2，报告 3 处行尾空格：

```text
src/LeonWinDock.Settings/App.xaml.cs:25
src/LeonWinDock.Settings/app.manifest:7
src/LeonWinDock.Settings/app.manifest:13
```

这三处均为既有文件原有内容，不是本次新增代码；按照“本任务不允许修改 C#、XAML、清单或现有实现”的约束，未做清理。它们是格式提示，不影响构建、运行或 Git 基线完整性，属于**非阻塞遗留项**。

### 6.3 报告归档后的状态

本报告是基线提交之后唯一新增的正式文件，将通过上述 docs 补充提交归档。归档后再次检查 `git status --short --branch`，要求并预期为 `## main`（干净）；最终状态以任务交付时的 Git 验证结果为准。

## 7. 最终结论

### 7.1 基线结论

**Git 基线：通过。**

- 原始提交 `165d25b` 完整保留，新基线提交 `7507aaa` 建立在其之上，历史可追溯、可对比、可回退。
- 基线提交时 `main` 分支包含 127 个受跟踪文件；报告归档后为 128 个（新增本报告 1 个），覆盖源码、测试、阶段报告、资源和项目配置。
- 阶段三点二报告已入库，未覆盖、重命名、移动或删除任何既有文档。
- 工作区在基线提交后干净；报告通过仅含该文件的补充提交归档，归档后保持干净。
- 未配置远程仓库，未执行 `git push`；本次没有执行任何禁止的 Git 破坏性命令。
- 未修改 C# 源码、XAML、测试逻辑、动画、Dock 输入、TopBar、任务栏、注册表、系统文件、依赖、.NET SDK 或 Windows App SDK 版本。
- 唯一修改的既有文件是 `.gitignore`，仅新增 `TestResults/` 和 `*.temp` 两条忽略规则。

### 7.2 项目文件纳入情况

- 源码：8 个项目、49 个 `.cs`、3 个 `.xaml`、8 个 `.csproj`，以及构建清单和发布配置，全部纳入。
- 测试：4 个项目、17 个 `.cs`、4 个 `.csproj`，全部纳入。
- 文档：11 个正式文档，包含阶段二、阶段二测试修正、阶段三、阶段三点一、阶段三点二报告，全部纳入。
- 资源：`resources/README.md` 和应用图标/图片资源全部纳入；当前没有大体积中间产物。
- 配置：`LeonWinDock.sln`、`Directory.Build.props`、`Directory.Packages.props`、`global.json` 全部纳入。
- AI 开发规则：根 `AGENTS.md` 与 `LeonWinDock_Doubao_AI_Kit/` 13 个文件已在初始提交中，保持受跟踪状态。

### 7.3 是否可进入阶段三点三

**可以进入阶段三点三 Jelly 动画开发。**

建议以 `7507aaa` 作为功能代码基线：该提交完整包含阶段三点二代码、测试和报告；其后的 docs 补充提交只新增本报告，不改变构建内容。后续 Jelly 动画开发可通过 Git 对比、审查和回退。

### 7.4 遗留与边界

- 非阻塞格式提示：`src/LeonWinDock.Settings/App.xaml.cs:25` 与 `src/LeonWinDock.Settings/app.manifest:7,13` 存在既有行尾空格；按任务禁令未修改。
- 本任务没有重新运行构建或测试，阶段三点二数字来自既有报告。
- 仓库无远程地址，本次未推送；如后续需要远程备份，应单独执行远程配置与推送任务。
- 未继续开发 Jelly 动画；本次工作在 Git 基线与报告交付后停止。
