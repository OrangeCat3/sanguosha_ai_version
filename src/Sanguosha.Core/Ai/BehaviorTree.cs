namespace Sanguosha.Core.Ai;

/// <summary>行为树节点单次评估的返回状态。</summary>
public enum BtStatus
{
    Failure,
    Success,
}

/// <summary>行为树节点接口。</summary>
public interface IBtNode<in TContext>
{
    BtStatus Tick(TContext context);
}

/// <summary>选择器节点（Fallback）：按优先级依次尝试子节点，第一个返回 Success 即短路成功。</summary>
public sealed class BtSelector<TContext> : IBtNode<TContext>
{
    private readonly IReadOnlyList<IBtNode<TContext>> _children;

    public BtSelector(params IBtNode<TContext>[] children)
    {
        _children = children;
    }

    public BtSelector(IReadOnlyList<IBtNode<TContext>> children)
    {
        _children = children;
    }

    public BtStatus Tick(TContext context)
    {
        for (var i = 0; i < _children.Count; i++)
        {
            if (_children[i].Tick(context) == BtStatus.Success)
            {
                return BtStatus.Success;
            }
        }

        return BtStatus.Failure;
    }
}

/// <summary>顺序节点（Sequence）：依次执行子节点，全部返回 Success 才成功，遇 Failure 立即短路。</summary>
public sealed class BtSequence<TContext> : IBtNode<TContext>
{
    private readonly IReadOnlyList<IBtNode<TContext>> _children;

    public BtSequence(params IBtNode<TContext>[] children)
    {
        _children = children;
    }

    public BtSequence(IReadOnlyList<IBtNode<TContext>> children)
    {
        _children = children;
    }

    public BtStatus Tick(TContext context)
    {
        for (var i = 0; i < _children.Count; i++)
        {
            if (_children[i].Tick(context) == BtStatus.Failure)
            {
                return BtStatus.Failure;
            }
        }

        return BtStatus.Success;
    }
}

/// <summary>条件叶节点：谓词成立时返回 Success，否则返回 Failure。</summary>
public sealed class BtCondition<TContext> : IBtNode<TContext>
{
    private readonly Func<TContext, bool> _predicate;

    public BtCondition(Func<TContext, bool> predicate)
    {
        _predicate = predicate;
    }

    public BtStatus Tick(TContext context) =>
        _predicate(context) ? BtStatus.Success : BtStatus.Failure;
}

/// <summary>动作叶节点：尝试生成决策并写入上下文，成功返回 Success，否则返回 Failure。</summary>
public sealed class BtAction<TContext> : IBtNode<TContext>
{
    private readonly Func<TContext, bool> _action;

    public BtAction(Func<TContext, bool> action)
    {
        _action = action;
    }

    public BtStatus Tick(TContext context) =>
        _action(context) ? BtStatus.Success : BtStatus.Failure;
}
