# Animusphere 换机协作

换机先读[第二轮审查](reviews/p1/README.md)。C、D、F、G 原始分支不含集成修复，后续工作从[统一基点](NEXT_TASKS.md)派生。无 MATLAB 可跑冻结数据测试，缺 SciPy 时把独立 QZ 复验记为 Blocked。

当前以 D:\00-Code\Animusphere 为 Windows 主仓库。目录名、解决方案和程序集均使用 Animusphere。Codex、Antigravity、Copilot 和 Rider 共用 Git 中的[项目状态](PROJECT_STATUS.md)与[任务分配](NEXT_TASKS.md)。保留原任务工作树和分支，不在其中覆盖他人改动。

## 恢复上下文

1. 在新机器的空目标目录克隆私有仓库 `git clone git@github.com:MagicGunner/Animusphere.git`。已存在时进入现有主仓库，禁止重新初始化。
2. 执行下列只读检查和 fetch。确认工作树干净、原分支未分叉后，主分支只允许 `git merge --ff-only origin/master`。
3. 阅读 AGENTS.md、最新状态、ADR 与本人任务书。每项一个独立工作树，基点须包含前置提交。已有分支先核对，不能重建或重置。只有集成人改共享契约、锁文件和工作流。
4. Rider 打开任务目录的 Animusphere.slnx。V 单独打开实验解决方案。安装与 global.json 匹配的稳定 .NET 10.0.1xx SDK，至少 10.0.115。执行[锁定构建与复验](reviews/p0/README.md)。禁止以取消、跳过或无 Runner 的作业充当通过。

```powershell
git remote -v
git status -sb
git fetch origin
git worktree list
git branch -avv
git log --graph --oneline --all -16
```

当前主机在本会话直连 SSH 22 失败。已验证 GitHub SSH 443 可用。遇到同类问题可单次执行下列命令，前提是已核实并信任 github.com 的主机密钥。不要关闭主机密钥检查或在远程地址中加入令牌。

```powershell
git -c "core.sshCommand=ssh -o HostName=ssh.github.com -p 443 -o HostKeyAlias=github.com -o StrictHostKeyChecking=yes" fetch origin
```

## 参考与证据

- 本地 CUFSM_ROOT 指向 D:\00-Code\cufsm-git，只读锁定 ab449cef8d05bb489df591d2e5b4e74571a793f5。运行清单复核后在独立副本生成 MATLAB 基准，禁止直接执行会写文件的上游脚本。
- 本机 MATLAB 可用 D:\Program Files\MATLAB\R2026b\bin\matlab.exe。其他机器先验证入口和授权。C0 的搜索路径探测不能作为官方运行配置。
- D:\00-Code\pyCUFSM 仅为可选参考，不能作为独立真值。最终用户不依赖 MATLAB 或 Python。
- 推送前检查 diff、忽略项、许可与数据来源。禁止提交密钥、公司资料、真实工程数据或未授权附件。交付记录基点、命令、平台、通过与受阻的证据，推送后比对远程 SHA，禁止强推。
