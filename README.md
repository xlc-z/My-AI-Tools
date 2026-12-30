# My-AI-Tools

个人自写的 AI 工具合集。`main` 分支只放本说明，工具源码放在各自的**孤儿分支**（orphan branch）中，与 `main` 没有共同历史。

***

## 规则

1. `main` 分支只维护这份 README，不存放任何工具源码
2. 一个工具对应一个孤儿分支，与 `main` 无共同历史
3. 分支名用简短英文，小写字母加短横线（如 `xxx-yyy`）
4. 每个分支根目录自带 `README.md`：用途、运行方法、依赖
5. 不入库的内容：模型权重（`.gguf` 等）、构建产物、密钥 / token / 密码等敏感信息
6. 各工具可自由选用语言和框架，互不约束

## 注意事项

- GitHub 首页默认只显示 `main` 分支，要看其他工具的源码需切换到对应分支
- 只克隆某个工具：`git clone -b <分支名> https://github.com/zack2323-c/My-AI-Tools.git`
- Issues、Releases、代码搜索默认以 `main` 为准，不区分分支
- 各分支共享同一个对象库，仓库体积是所有分支累计的
- 删除分支后 GitHub 不会立刻物理删除其中的 commit 对象（短期内仍可用原 SHA 访问），含敏感内容的提交不能只靠删分支来补救

## 新增一个工具（孤儿分支）

```powershell
git checkout --orphan <工具名>
git rm -rf --cached .
# 放入该工具的源码（分支里不需要 main 的 README）
git add .
git commit -m "Add <工具名>"
git push -u origin <工具名>
git checkout main
```

## 分支列表

https://github.com/zack2323-c/My-AI-Tools/branches
