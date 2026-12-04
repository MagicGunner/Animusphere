# Animusphere 换机与协作

主分支 master 保存命名及规划基线。任务 A 在 codex/a 独立工作树审计，阶段记录位于该分支的 docs/upstream/README.md。未经审查不要合并。尚未执行 B、C0、V。解决方案 Animusphere.slnx 由 B 创建，当前可在 Rider 打开目录阅读。

## 在另一台电脑继续

1. 用有私有仓库权限的账号登录，在空目录克隆 Animusphere。禁止覆盖已有目录。打开 AGENTS.md，核对 origin、分支、工作树和状态。
2. 执行 `git fetch origin` 和 `git log --oneline --all -8`。如已有远程 codex/a 且本地无同名分支，用 `git worktree add --track -b codex/a ../Animusphere-a origin/codex/a`。已有分支先查 `git worktree list`，只在干净且无分叉时快进。
3. 在任务工作树打开 Codex、Antigravity 或 Rider。按最近的阶段记录续作。一个工作树同一时间只交给一个写入者。后续任务从含依赖的提交另开分支。
4. 原版 CUFSM 在仓库外另行获取，核对 [锁定版本](03-port.md)。本机路径只是示例，换机使用环境变量 CUFSM_ROOT 指向只读检出。禁止提交本地数据、授权信息及上游未审查文件。

## 当前目录被占用时

退出编辑器、终端和当前会话，在父目录打开 PowerShell，确认旧目录是仓库根、状态干净且目标 Animusphere 不存在。记下 git worktree list 中各工作树的绝对路径。使用 Rename-Item -LiteralPath 指定旧目录，-NewName Animusphere，不带 Force。失败则停止。

重命名后进入新主目录，执行 git worktree repair 并传入各关联工作树的新绝对路径。核查每个目录的 git status、git rev-parse HEAD、git remote -v 和 git worktree list，再重新打开项目。不要重新初始化 Git。
