import { Component } from '@angular/core';
import { RouterLink } from '@angular/router';
@Component({ selector: 'app-no-access', imports: [RouterLink], template: `<div class="empty"><h1>No access</h1><p>Your role does not include this page. Ask the owner if you need it.</p><a class="button primary" routerLink="/">Go to overview</a></div>` })
export class NoAccess {}
