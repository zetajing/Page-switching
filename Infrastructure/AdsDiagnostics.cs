using System.Diagnostics;

namespace Page_switching;

internal static class AdsDiagnostics
{
    // 同时保留失败步骤和底层原因；只取根异常会丢失变量名、请求阶段或撤销失败提示。
    internal static string DescribeException(Exception exception)
    {
        if (exception is AggregateException aggregate)
        {
            // 提交和撤销可能同时失败，两个原因都要显示，不能只保留其中一个。
            var messages = new List<string>();
            foreach (Exception failure in aggregate.InnerExceptions)
            {
                messages.Add(DescribeException(failure));
            }

            return string.Join("；", messages);
        }

        string message = $"{exception.GetType().Name}：{exception.Message}";
        if (exception.InnerException is null)
        {
            return message;
        }

        // 部分上层异常已带有完整原因，避免在界面重复显示相同的错误。
        string cause = DescribeException(exception.InnerException);
        if (!message.Contains(cause, StringComparison.Ordinal))
        {
            message += " → " + cause;
        }

        return message;
    }

    // 每行都带操作日志前缀，重新打开日志和复制记录时仍能保留完整异常链及调用位置。
    internal static void RecordException(string operation, Exception exception)
    {
        Debug.WriteLine(operation + "：" + exception);
        char[] separators = { '\r', '\n' };
        string[] lines = exception.ToString().Split(separators, StringSplitOptions.RemoveEmptyEntries);
        foreach (string line in lines)
        {
            OperationJournal.Record("ADS 诊断", operation + "：" + line.Trim());
        }
    }
}
