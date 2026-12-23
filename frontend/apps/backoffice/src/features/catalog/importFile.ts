import type { ImportPreviewItem } from '@mawi/api-client';

/** Cabeçalho e exemplo do arquivo (SPEC-CAT-001 §3): uma linha por tamanho. */
export const IMPORT_TEMPLATE = [
  'sku;nome;descricao;preco;custo;categoria;tamanho;cor;estoque;codigo_barras;fotos',
  'SAND01;Sandália Rosa;Fecho em velcro;44,90;20,00;Sandálias;19/20;;2;;sandalia-1.jpg|sandalia-2.jpg',
  'SAND01;Sandália Rosa;;44,90;20,00;Sandálias;21/22;;1;;',
  'MEIA01;Meia Infantil;;12,90;;Meias;;;10;;meia.jpg',
  '',
].join('\r\n');

const BOM = '\uFEFF';

/** O Excel só reconhece os acentos de um CSV em UTF-8 quando ele começa com BOM. */
export const templateBlob = () => new Blob([BOM + IMPORT_TEMPLATE], { type: 'text/csv;charset=utf-8' });

/** CA-CAT-12: UTF-8 e, se o arquivo não for válido, Windows-1252 (o "CSV" do Excel brasileiro). */
export function decodeCsv(bytes: ArrayBuffer | Uint8Array): string {
  try {
    return new TextDecoder('utf-8', { fatal: true }).decode(bytes);
  } catch {
    return new TextDecoder('windows-1252').decode(bytes);
  }
}

/** Planilha do Excel (.xlsx é um zip, .xls é OLE) escolhida no lugar do CSV. */
export function isSpreadsheet(bytes: Uint8Array): boolean {
  return (bytes[0] === 0x50 && bytes[1] === 0x4b) || (bytes[0] === 0xd0 && bytes[1] === 0xcf);
}

const key = (name: string) => name.trim().toLowerCase();

export type PhotoFiles = ReadonlyMap<string, File>;

/** Junta as fotos escolhidas pelo nome, sem diferenciar maiúsculas; a última escolhida vale. */
export function addPhotos(current: PhotoFiles, files: Iterable<File>): PhotoFiles {
  const next = new Map(current);
  for (const file of files) next.set(key(file.name), file);
  return next;
}

export interface PhotoPlan {
  /** Citadas no arquivo e escolhidas: só estas sobem. */
  toUpload: File[];
  /** Citadas e não escolhidas, por produto. */
  missing: { item: ImportPreviewItem; names: string[] }[];
}

export function planPhotos(items: ImportPreviewItem[], photos: PhotoFiles): PhotoPlan {
  const toUpload = new Map<string, File>();
  const missing: PhotoPlan['missing'] = [];
  for (const item of items) {
    const names: string[] = [];
    for (const name of item.photos) {
      const file = photos.get(key(name));
      if (file) toUpload.set(key(name), file);
      else names.push(name);
    }
    if (names.length > 0) missing.push({ item, names });
  }
  return { toUpload: [...toUpload.values()], missing };
}

const PARALLEL_UPLOADS = 3;

/**
 * Envia as fotos poucas de cada vez e anota em `uploaded` o id de cada uma que subiu. Devolve as que falharam:
 * chamar de novo com o mesmo `uploaded` reenvia só essas.
 */
export async function uploadPhotos(
  files: File[],
  uploaded: Map<File, string>,
  upload: (file: File) => Promise<string>,
  onProgress: (done: number) => void,
): Promise<File[]> {
  const queue = files.filter((f) => !uploaded.has(f));
  const failed: File[] = [];
  let done = files.length - queue.length;
  onProgress(done);
  const worker = async () => {
    for (let file = queue.shift(); file; file = queue.shift()) {
      try {
        uploaded.set(file, await upload(file));
      } catch {
        failed.push(file);
      }
      done += 1;
      onProgress(done);
    }
  };
  await Promise.all(Array.from({ length: PARALLEL_UPLOADS }, worker));
  return failed;
}

/** Nome do arquivo → id enviado, no formato que a importação espera. */
export function imageMap(files: File[], uploaded: ReadonlyMap<File, string>): Record<string, string> {
  return Object.fromEntries(files.flatMap((f) => {
    const id = uploaded.get(f);
    return id ? [[f.name, id]] : [];
  }));
}

/** Peças do produto: soma dos tamanhos ou o saldo do próprio produto. */
export const itemStock = (item: ImportPreviewItem): number =>
  item.variants.length > 0 ? item.variants.reduce((sum, v) => sum + (v.stock ?? 0), 0) : (item.stock ?? 0);
