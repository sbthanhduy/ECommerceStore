export type Sale = {
    productId: number;
    productName: string;
    pictureUrl: string;
    price: number;
    salePrice?: number | null;
    startsAt?: string | null;
    endsAt?: string | null;
    limit?: number | null;
    status: 'None' | 'Scheduled' | 'Running' | 'Ended';
    variants: SaleVariant[];
}

export type SaleVariant = {
    id: number;
    name: string;
    price: number;
    salePrice?: number | null;
}

export type SaleToSave = {
    salePrice: number | null;
    variants: {id: number, salePrice: number | null}[];
    startsAt: string;
    endsAt: string;
    limit: number | null;
}
