import type { Root } from 'mdast';
import { render } from 'mermaid';
import { visit } from 'unist-util-visit';
import type { VFile } from 'vfile';

// Mermaid 13 emits SVG in Node. Keep `chart` on the component for Markdown exports.
export function remarkMermaidSvg() {
  return async (tree: Root, file: VFile) => {
    const jobs: Promise<void>[] = [];
    visit(tree, 'mdxJsxFlowElement', (node) => {
      if (node.name !== 'Mermaid') return;
      const chart = node.attributes.find(
        (attr) => attr.type === 'mdxJsxAttribute' && attr.name === 'chart',
      );
      if (chart?.type !== 'mdxJsxAttribute' || typeof chart.value !== 'string')
        file.fail('Expected a Mermaid diagram as text', node);
      const text = chart.value;
      const id = `diagram-${jobs.length}`;
      jobs.push(
        render(id, text, {
          config: {
            theme: 'neutral',
            securityLevel: 'strict',
            flowchart: {
              rankSpacing: 24,
              nodeSpacing: 20,
              padding: 8,
              wrappingWidth: 176,
            },
          },
          availableWidth: 740,
        }).then(({ svg, warnings, width, height }) => {
          for (const warning of warnings) file.fail(warning.message, node);
          for (const [name, value] of Object.entries({ svg, width, height })) {
            node.attributes.push({
              type: 'mdxJsxAttribute',
              name,
              value: String(value),
            });
          }
        }),
      );
    });
    await Promise.all(jobs);
  };
}
