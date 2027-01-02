import { Accordion, Accordions } from 'fumadocs-ui/components/accordion';
import { Card, Cards } from 'fumadocs-ui/components/card';
import { CodeBlockTab } from 'fumadocs-ui/components/codeblock';
import { File, Files, Folder } from 'fumadocs-ui/components/files';
import { ImageZoom } from 'fumadocs-ui/components/image-zoom';
import { Step, Steps } from 'fumadocs-ui/components/steps';
import { Tab, Tabs } from 'fumadocs-ui/components/tabs';
import { TypeTable } from 'fumadocs-ui/components/type-table';
import defaultMdxComponents from 'fumadocs-ui/mdx';
import type { MDXComponents } from 'mdx/types';
import type { ComponentProps } from 'react';
import {
  BenchSource,
  BenchTable,
  BenchValue,
  FeatureComparison,
  FeatureCount,
} from '@/components/bench-data';
import { BenchChart, LeadChart, PeerChart } from '@/components/charts';
import { EcsDemo } from '@/components/demo';
import { FeedbackBlock } from '@/components/feedback/client';
import { Mermaid } from '@/components/mermaid';
import { Stat, Stats } from '@/components/stats';
import { accordionId } from '@/lib/accordion';

type Block = { 'data-block'?: string };

function ExampleAccordion({
  id,
  title,
  ...props
}: ComponentProps<typeof Accordion>) {
  const anchor =
    id ?? (typeof title === 'string' ? accordionId(title) : undefined);
  return <Accordion {...props} id={anchor} title={title} />;
}

function paragraph(props: ComponentProps<'p'> & Block) {
  if (props['data-block'] !== 'feedback' || !props.id) return <p {...props} />;
  return (
    <FeedbackBlock id={props.id}>
      <p {...props} />
    </FeedbackBlock>
  );
}

function listItem({ children, ...props }: ComponentProps<'li'> & Block) {
  return (
    <li {...props}>
      {props['data-block'] === 'feedback' && props.id ? (
        <FeedbackBlock id={props.id}>{children}</FeedbackBlock>
      ) : (
        children
      )}
    </li>
  );
}

export const mdxComponents: MDXComponents = {
  ...defaultMdxComponents,
  img: (props: ComponentProps<'img'>) => (
    <ImageZoom {...(props as ComponentProps<typeof ImageZoom>)} />
  ),
  Accordion: ExampleAccordion,
  Accordions,
  BenchChart,
  BenchSource,
  BenchTable,
  BenchValue,
  Card,
  Cards,
  p: paragraph,
  li: listItem,
  EcsDemo,
  FeatureComparison,
  FeatureCount,
  File,
  Files,
  Folder,
  LeadChart,
  Mermaid,
  PeerChart,
  Stat,
  Stats,
  Step,
  Steps,
  // Include inactive examples in prerendered HTML as well as the Markdown copies.
  Tab: (props: ComponentProps<typeof Tab>) => <Tab {...props} keepMounted />,
  CodeBlockTab: (props: ComponentProps<typeof CodeBlockTab>) => (
    <CodeBlockTab {...props} keepMounted />
  ),
  Tabs,
  TypeTable,
};
