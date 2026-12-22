const fs=require('fs');
let seed=18;
function rnd(){seed=(seed*16807)%2147483647;return seed/2147483647}
let s=`<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1050 204" preserveAspectRatio="none">
<defs>
<linearGradient id="sky" x2="0" y2="1"><stop stop-color="#2585e8"/><stop offset=".38" stop-color="#83c9ff"/><stop offset=".65" stop-color="#ffd19d"/><stop offset="1" stop-color="#ffedc5"/></linearGradient>
<linearGradient id="haze"><stop stop-color="#084ea9"/><stop offset=".35" stop-color="#1166c9" stop-opacity="1"/><stop offset=".64" stop-color="#2075d9" stop-opacity="0"/></linearGradient>
<linearGradient id="water" x2="0" y2="1"><stop stop-color="#f5d6b3"/><stop offset="1" stop-color="#54a2ee"/></linearGradient>
<radialGradient id="glow"><stop stop-color="#fff5be"/><stop offset="1" stop-color="#ff9072" stop-opacity="0"/></radialGradient>
<path id="pine" d="M0 0l-2 9 1.1-.3-3.5 7.5 2-.6-4 8.4 2.8-1-5 10 3-1-5.3 10 4-1.2-6 10 5-1.3-7 11 6-1.3-8 12 6-1.1-9 13.4 7.4-2-9 13.5L-2 91v9h4v-9l20 4-10-14 8.5 2.5L11 69l6 2.5-8-13 6 3-7-13.2 5 2.7-6.5-11.2 5 1.9L6 31l3.5 1.2L4 22l3 1-4-7.5 2 .8L1 8l1 .7z"/>
</defs><rect width="1050" height="204" fill="url(#sky)"/>
<circle cx="756" cy="105" r="189" fill="url(#glow)"/><circle cx="756" cy="105" r="49" fill="#fff2c7"/>`;
for(let i=0;i<64;i++){let x=295+rnd()*750,y=rnd()*70,w=rnd()*1.25;s+='<circle fill="#fff" opacity=".65" cx="'+x.toFixed(1)+'" cy="'+y.toFixed(1)+'" r="'+w.toFixed(1)+'"/>'}
s+=`<g fill="#e6f4ff" opacity=".6"><path d="M447 79q31-10 73-9 30-10 68-4 28 1 43-3l29 2-82 6 17 2-31 2-16 5zM797 57l77-8 28 1 40-6 93 10-122 5 6-3zM516 40l76-7 42 3 36-4 24 2-89 6z"/><path d="M638 98l92-6 16 1-36 4zM772 87l87-11 20 9z"/></g>
<path fill="#85b4db" d="M390 139 531 72l40 23 24-7 49 23 26-9 13 3 14-5 42 20 17 3 23-5 46-26 14 2 47-27 56 41 110-26v95H320z"/>
<path fill="#649bd0" d="M328 124 496 68l51 24 14-3 32 21 24-7 57 16 17 1 57 15 37-5 54-23 23 2 56-30 137-30v127H320z"/>
<path fill="#4388c1" d="M352 60l106 11 65 21 46 20 30 5 54 20 29 2 55 15H349zm407 91 72-29 38-8 66-32 119-44v120z"/>
<path fill="#2d74b4" d="M325 45q104 14 197 61l96 28 93 23H325zm473 110 58-19 76-16 123-78v120z"/>
<path fill="url(#water)" d="M470 149h537v65H470z"/>`;
for(let i=0;i<98;i++){let y=rnd()*57,x=755+(rnd()-.5)*(71+y*2);s+='<rect fill="#fff2c2" opacity="'+(.25+rnd()*.65).toFixed(2)+'" x="'+x.toFixed(1)+'" y="'+(149+y).toFixed(1)+'" width="'+(rnd()*26).toFixed(1)+'" height="'+(.6+rnd()*1.2).toFixed(1)+'"/>'}
function ridge(color,points,n,size){s+='<g fill="'+color+'"><path d="M'+points.join(' ')+'L'+(points[0][0]<500?points[0][0]:points.at(-1)[0])+','+(points[0][0]<500?points.at(-1)[1]+7:points[0][1]+7)+'Z"/>';for(let i=0;i<n;i++){let x=points[0][0]+rnd()*(points.at(-1)[0]-points[0][0]),j=points.findIndex(p=>x<p[0]),[a,b]=points[j-1],[u,v]=points[j],y=b+(v-b)*(x-a)/(u-a),h=(.15+rnd())*size*(.09+Math.min(1,Math.abs(751-x)/230));s+='<use href="#pine" transform="translate('+x.toFixed(1)+' '+(y-h+2).toFixed(1)+') scale('+(h/100).toFixed(3)+')"/>'}s+='</g>'}
ridge('#2766ac',[[344,77],[460,105],[566,132],[657,147],[689,152],[707,154]],155,20);
ridge('#1b5396',[[777,155],[790,155],[848,142],[956,110],[1052,81]],160,19);
ridge('#154888',[[341,64],[498,124],[604,151],[651,158],[702,164],[727,166]],200,33);
ridge('#103d75',[[748,177],[767,173],[838,161],[904,125],[964,112],[1055,102]],162,31);
s+=`<g transform="translate(905 50)" fill="#082850" stroke="#082850"><path d="M-17 31h36l-2 17h-33z"/><path stroke-width="3" d="M-14 47l-6 43m34-43 7 39M-26 45h52m-42 1 34 29M16 46-19 79" fill="none"/><path fill="#ffb479" d="M-17 32h34v11h-34z"/><path stroke-width="2" d="M-11 32v12m7-12v12m8-12v12m8-12v12M-24 31 0 19l23 12ZM6 20V-8"/><path fill="none" d="M-25 46v-6h50v6M-17 70h34L-4 49"/></g>
<path d="M650 77q5-2 9 2 3-5 9-5m3-16q6-1 9 3 4-6 9-6m-2 23q4-1 7 2 3-4 7-4" fill="none" stroke="#175288" stroke-linecap="round" stroke-width="1.7"/>`;
ridge('#0c3769',[[332,87],[473,139],[536,169],[624,182],[735,206]],134,57);
ridge('#08294f',[[788,207],[885,181],[939,145],[1018,113],[1054,96]],113,74);
s+=`<g fill="#072343"><use href="#pine" transform="translate(1012 9) scale(1.46)"/><use href="#pine" transform="translate(968 34) scale(1.29)"/><use href="#pine" transform="translate(561 109) scale(.96)"/></g><rect width="1050" height="204" fill="url(#haze)"/></svg>`;
fs.writeFileSync('assets/dusk.svg',s);

