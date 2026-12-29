import { sites } from '../routes.mjs';

export const siteKeys=Object.keys(sites);
export const permission=key=>({origins:[new URL(sites[key].address).origin+'/*']});

// Keep one public route per custom host. Only Chrome's grant and exact script
// registration survive a restart, with no separate storage or visit log.
export const maxChoices=8;
export function accessFor(page){
  if(!page||!/^https:\/\/[a-z0-9.-]+$/u.test(page.origin))throw Error('origin');
  return {origins:[page.origin+'/*']};
}
