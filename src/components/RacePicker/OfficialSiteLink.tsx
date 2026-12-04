export function OfficialSiteLink({ url, className }: { url: string | null; className: string }) {
  if (url === null) return null;
  return <a className={className} href={url} target="_blank" rel="noopener noreferrer">Official site ↗</a>;
}
