import { ParamMap } from '@angular/router';

export class ShopParams {
    brands: string[] = [];
    types: string[] = [];
    onSale = false;
    sort = 'name';
    pageNumber = 1;
    pageSize = 10;
    search = '';
    // Looks for products that match the meaning of the search, instead of their name
    similar = false;

    get hasFilters() {
        return this.onSale || this.brands.length > 0 || this.types.length > 0;
    }

    /** The shop page keeps everything in its address, so links, reloading and going back work. */
    static fromUrl(url: ParamMap) {
        const params = new ShopParams();
        params.brands = url.getAll('brands');
        params.types = url.getAll('types');
        params.onSale = url.get('onSale') === 'true';
        params.sort = url.get('sort') ?? params.sort;
        params.pageNumber = Math.max(1, Math.floor(Number(url.get('page'))) || 1);
        params.pageSize = 12;
        params.search = url.get('search')?.trim() ?? '';
        params.similar = url.get('similar') === 'true' && !!params.search;
        return params;
    }
}
