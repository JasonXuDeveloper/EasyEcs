import { ImageZoom } from 'fumadocs-ui/components/image-zoom';
import { useI18n } from 'fumadocs-ui/contexts/i18n';

export function Mermaid({
  svg,
  width,
  height,
}: {
  chart: string;
  svg: string;
  width: string;
  height: string;
}) {
  const { locale } = useI18n();
  return (
    <div className="not-prose my-6 flex justify-center [&_svg]:h-auto [&_svg]:max-w-full [&_svg]:cursor-zoom-in dark:[&_svg]:invert-[.88]">
      <ImageZoom
        width={Math.ceil(Number(width))}
        height={Math.ceil(Number(height))}
        src={`data:image/svg+xml;charset=utf-8,${encodeURIComponent(svg)}`}
        alt={locale === 'zh' ? '放大图表' : 'Enlarge diagram'}
        zoomInProps={{
          className: 'w-full h-full object-contain dark:invert-[.88]',
        }}
      >
        <span className="sr-only">
          {locale === 'zh' ? '放大图表' : 'Enlarge diagram'}
        </span>
        <span
          className="block"
          // biome-ignore lint/security/noDangerouslySetInnerHtml: repository diagrams rendered in strict mode at build time
          dangerouslySetInnerHTML={{ __html: svg }}
        />
      </ImageZoom>
    </div>
  );
}
