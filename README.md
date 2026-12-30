# My-AI-Tools

个人自写的 AI 工具合集。每个工具存放在一个独立的**孤儿分支**（orphan branch）中，与 `main` 没有共同历史，源代码互不干扰。

***

## 工具列表

| 工具 | 说明 | 语言 / 技术栈 | 分支 |
| --- | --- | --- | --- |
| _（陆续添加）_ | | | |

***

## 分支约定

- `main` 只放本总览（README），不放工具源码
- 每个工具一个孤儿分支，分支名用简短英文（小写、短横线分隔）
- 分支内自带 `README.md`：用途、运行方法、依赖
- 模型权重、构建产物、密钥等大文件或敏感内容不入库
- 各工具可自由选用语言与框架

### 查看 / 克隆单个工具

```powershell
# 只克隆某个工具的分支
git clone -b <分支名> https://github.com/zack2323-c/My-AI-Tools.git
```

### 新增一个工具（孤儿分支）

```powershell
git checkout --orphan <工具名>
git rm -rf --cached .
# 放入该工具的源码（分支里不需要 main 的 README）
git add .
git commit -m "Add <工具名>"
git push -u origin <工具名>
git checkout main
```

## 说明

仓库内容持续更新，收录本人自写的 AI 相关工具源代码。
