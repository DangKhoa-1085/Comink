import ReactMarkdown, { type Components } from 'react-markdown'
import remarkGfm from 'remark-gfm'
import remarkMath from 'remark-math'
import rehypeKatex from 'rehype-katex'
import 'katex/dist/katex.min.css'

/**
 * Chuẩn hóa cặp dấu công thức LaTeX `\[...\]` và `\(...\)` thành `$$...$$` / `$...$`
 * để remark-math + rehype-katex hiển thị đúng, đồng thời giữ nguyên nội dung bên trong code block.
 */
function normalizeMathDelimiters(raw: string): string {
  const codePattern = /(```[\s\S]*?```|`[^`\n]*`)/g
  return raw
    .split(codePattern)
    .map((segment, index) => {
      if (index % 2 === 1) {
        return segment
      }
      return segment
        .replace(/\\\[([\s\S]+?)\\\]/g, (_m, expr: string) => `\n$$\n${expr.trim()}\n$$\n`)
        .replace(/\\\((.+?)\\\)/g, (_m, expr: string) => `$${expr.trim()}$`)
    })
    .join('')
}

const markdownComponents: Components = {
  h1: ({ children }) => (
    <h1 className="mt-3 mb-1.5 text-base font-bold text-slate-900 first:mt-0 dark:text-white">
      {children}
    </h1>
  ),
  h2: ({ children }) => (
    <h2 className="mt-3 mb-1.5 text-[15px] font-bold text-slate-900 first:mt-0 dark:text-white">
      {children}
    </h2>
  ),
  h3: ({ children }) => (
    <h3 className="mt-2.5 mb-1 text-sm font-bold text-slate-900 first:mt-0 dark:text-white">
      {children}
    </h3>
  ),
  h4: ({ children }) => (
    <h4 className="mt-2 mb-1 text-sm font-semibold text-slate-900 first:mt-0 dark:text-white">
      {children}
    </h4>
  ),
  p: ({ children }) => (
    <p className="my-1.5 leading-relaxed first:mt-0 last:mb-0">{children}</p>
  ),
  strong: ({ children }) => (
    <strong className="font-bold text-slate-900 dark:text-white">{children}</strong>
  ),
  em: ({ children }) => <em className="italic">{children}</em>,
  ul: ({ children }) => (
    <ul className="my-1.5 list-disc space-y-1 pl-5 first:mt-0 last:mb-0">{children}</ul>
  ),
  ol: ({ children }) => (
    <ol className="my-1.5 list-decimal space-y-1 pl-5 first:mt-0 last:mb-0">{children}</ol>
  ),
  li: ({ children }) => <li className="leading-relaxed [&>p]:my-0.5">{children}</li>,
  hr: () => <hr className="my-3 border-slate-200 dark:border-slate-700" />,
  blockquote: ({ children }) => (
    <blockquote className="my-2 border-l-2 border-sky-400 pl-3 italic text-slate-600 dark:text-slate-300">
      {children}
    </blockquote>
  ),
  pre: ({ children }) => (
    <pre className="my-2 overflow-x-auto rounded-xl bg-slate-900 p-3 font-mono text-xs leading-relaxed text-slate-100 [&_code]:bg-transparent [&_code]:p-0 [&_code]:text-inherit">
      {children}
    </pre>
  ),
  code: ({ children }) => (
    <code className="rounded bg-slate-200/80 px-1.5 py-0.5 font-mono text-[0.85em] text-slate-900 dark:bg-slate-800 dark:text-slate-100">
      {children}
    </code>
  ),
  table: ({ children }) => (
    <div className="my-2 overflow-x-auto rounded-lg border border-slate-200 dark:border-slate-700">
      <table className="w-full border-collapse text-left text-xs">{children}</table>
    </div>
  ),
  thead: ({ children }) => (
    <thead className="bg-slate-100/80 dark:bg-slate-800/80">{children}</thead>
  ),
  th: ({ children }) => (
    <th className="border-b border-slate-200 px-2.5 py-1.5 font-semibold dark:border-slate-700">
      {children}
    </th>
  ),
  td: ({ children }) => (
    <td className="border-t border-slate-200/80 px-2.5 py-1.5 dark:border-slate-800">
      {children}
    </td>
  ),
  a: ({ href, children }) => (
    <a
      href={href}
      target="_blank"
      rel="noopener noreferrer"
      className="font-medium text-sky-600 underline hover:text-sky-700 dark:text-sky-400 dark:hover:text-sky-300"
    >
      {children}
    </a>
  ),
}

interface AiMarkdownContentProps {
  content: string
  className?: string
}

/**
 * Hiển thị phản hồi từ AI với đầy đủ định dạng Markdown (in đậm, tiêu đề, danh sách, bảng, code)
 * và công thức toán LaTeX ($...$, $$...$$) an toàn XSS (không dùng rehype-raw).
 */
export function AiMarkdownContent({ content, className = '' }: AiMarkdownContentProps) {
  const normalized = normalizeMathDelimiters(content)

  return (
    <div
      className={`min-w-0 break-words text-sm leading-relaxed [&_.katex-display]:my-2 [&_.katex-display]:overflow-x-auto [&_.katex]:text-[0.95em] ${className}`}
    >
      <ReactMarkdown
        remarkPlugins={[remarkGfm, remarkMath]}
        rehypePlugins={[rehypeKatex]}
        components={markdownComponents}
      >
        {normalized}
      </ReactMarkdown>
    </div>
  )
}
