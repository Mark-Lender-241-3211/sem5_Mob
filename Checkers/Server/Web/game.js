'use strict';
const $ = id => document.getElementById(id);
const show = (id,visible) => $(id).hidden = !visible;
const text = (id,value) => $(id).textContent = value;
const key = location.hash.slice(1);
const levels = ['Лёгкий','Средний','Сложный'];
const square = i => String.fromCharCode(97+i%8)+(8-Math.floor(i/8));
let socket, state, selected=-1, pending=false, mode='Computer';

function send(type,extra={}){
    if (!state || pending || socket.readyState!==WebSocket.OPEN) return;
    pending=true;
    socket.send(JSON.stringify({type,revision:state.revision,...extra}));
}

function chooseMode(value){
    mode=value;
    for (const button of document.querySelectorAll('[data-mode]')){
        const chosen=button.dataset.mode===mode;
        button.classList.toggle('active',chosen);
        button.setAttribute('aria-pressed',chosen);
    }
    show('levels',mode!=='Network');
    show('whiteChoice',mode==='Exhibition');
    text('blackTitle',mode==='Exhibition'?'Чёрные':'Сложность бота');
    text('start',{Computer:'Начать партию',Network:'Создать приглашение',Exhibition:'Смотреть партию'}[mode]);
    text('description',{Computer:'Ты играешь белыми и ходишь первым.',Network:'Сыграй с другом в одной сети. Для подключения ему нужен только браузер.',Exhibition:'Выбери уровень для каждой стороны. Партию можно смотреть по шагам.'}[mode]);
}
for(const button of document.querySelectorAll('[data-mode]')) button.onclick=()=>chooseMode(button.dataset.mode);
chooseMode(mode);
$('start').onclick=()=>send('start',{mode,whiteLevel:$('white').selectedIndex,blackLevel:$('black').selectedIndex});
for(const cmd of ['again','offer','accept','decline']) $(cmd).onclick=()=>send(cmd);
$('pause').onclick=()=>send(state.paused?'resume':'pause');
$('one').onclick=()=>send('step');
$('resign').onclick=()=>{if(confirm('Сдаться в этой партии?'))send('resign')};
$('back').onclick=()=>{if(!state.active||state.outcome||confirm('Завершить партию и выйти в меню?'))send('menu')};
$('rules').onclick=()=>$('help').showModal();
document.addEventListener('keydown',e=>{
    if(e.key==='F1'){e.preventDefault();if(!e.repeat)$('help').open?$('help').close():$('help').showModal()}
});
$('address').onchange=()=>{
    $('link').value=$('address').value;
    text('copy','Скопировать ссылку');
};
$('copy').onclick=async()=>{
    try{await navigator.clipboard.writeText($('link').value);text('copy','Ссылка скопирована')}
    catch{$('link').select();text('copy','Нажми Ctrl+C для копирования')}
};

function tap(i){
    if(!state||pending||!state.moves.length)return;
    if(state.moves.some(m=>m.from===selected&&m.to===i)){send('move',{from:selected,to:i});return}
    if(state.forced<0){
        selected=state.moves.some(m=>m.from===i)&&selected!==i?i:-1;
        render();
        $('board').querySelector('[aria-label="'+square(i)+'"]').focus({preventScroll:true});
    }
}

// Индекс клетки одинаков для двух клиентов. Меняется только порядок вывода.
function drawBoard(s){
    const board=$('board');
    board.replaceChildren();
    for(let n=0;n<64;n++){
        const i=s.youWhite?n:63-n, row=Math.floor(i/8),col=i%8;
        const cell=document.createElement('button');
        cell.className='cell'+((row+col)%2?' dark':'');
        cell.setAttribute('aria-label',square(i));
        if(s.last?.from===i||s.last?.to===i)cell.classList.add('last');
        if(selected===i)cell.classList.add('selected');
        const pick=s.moves.some(m=>m.from===i),target=s.moves.some(m=>m.from===selected&&m.to===i);
        if(pick)cell.classList.add('pick');
        if(target)cell.classList.add('target');
        cell.tabIndex=pick||target?0:-1;
        const piece=s.board[i];
        if(piece!=='.'){
            const disc=document.createElement('span');
            disc.className='piece '+piece.toLowerCase()+(s.captured.includes(i)?' taken':'');
            if(piece===piece.toUpperCase())disc.textContent='♛';
            cell.append(disc);
        }
        if(n%8===0)cell.insertAdjacentHTML('beforeend','<small class="label rank">'+(8-row)+'</small>');
        if(n>=56)cell.insertAdjacentHTML('beforeend','<small class="label">'+square(i)[0]+'</small>');
        cell.onclick=()=>tap(i);
        board.append(cell);
    }
    for(const white of [true,false]){
        const count=[...s.board].filter((v,i)=>v.toLowerCase()===(white?'w':'b')&&!s.captured.includes(i)).length;
        const side=$(white===s.youWhite?'bottom':'top');
        const tag=s.active&&!s.outcome&&s.whiteTurn===white?'Сейчас ходят':'';
        const label=white?'Белые':'Чёрные';
        side.innerHTML='<span class="side"><i class="'+(white?'w':'b')+'"></i>'+label+'<small>'+count+'</small></span><span class="badge">'+tag+'</span>';
    }
}

function render(){
    const s=state, menu=s.mode==='Menu', watch=s.mode==='Exhibition', network=s.mode==='Network';
    const turn=s.whiteTurn===s.youWhite, playing=s.active&&!s.outcome;
    show('menu',menu);show('match',!menu);
    text('tip',watch?'Узлы – проверенные позиции, включая повторы. Оценка показана за цвет последнего хода.':
        'Выбери шашку, затем клетку с точкой. Если можно бить, обычный ход недоступен.');
    text('notice',s.message||'');show('notice',!!s.message);
    drawBoard(s);
    if(menu)return;
    const player=s.youWhite?'белых':'чёрных';
    text('mode',watch?'Белые: '+levels[s.whiteLevel]+' · Чёрные: '+levels[s.blackLevel]:
        (network?'По сети':levels[s.blackLevel]+' уровень')+' · Ты за '+player);
    text('status',s.outcome||(!s.active?'Ждём второго игрока':watch?
        (s.paused?'Пауза':s.whiteTurn?'Ход белых':'Ход чёрных'):
        turn?'Твой ход':network?'Ход соперника':'Бот думает…'));
    text('hint',s.outcome?(s.ready?'Ждём ответа соперника.':s.otherReady?'Соперник предлагает реванш.':'Партия завершена.'):
        !s.active?'Передай ссылку другу в той же сети. Выбери адрес Wi-Fi или Ethernet.':
        watch?(s.paused?'Можно посмотреть один шаг.':'Останови игру для пошагового разбора.'):
        !turn?'Дождись ответа соперника.':s.forced>=0?'Продолжи взятие этой же шашкой.':
        selected>=0?'Выбери поле с точкой.':s.moves[0]?.taken>=0?'Взятие обязательно.':'Выбери шашку.');
    show('invite',network&&!s.active&&s.youWhite);
    if(s.invitations.length){
        $('address').replaceChildren(...s.invitations.map(link=>{
            const ip=new URL(link).hostname;
            return new Option(ip==='127.0.0.1'?'Только этот компьютер':ip,link);
        }));
        $('address').onchange();
        $('local').href=s.invitations.at(-1);
        if(s.invitations.length===1)text('hint','Сетевой адрес не найден. Можно сыграть на этом компьютере.');
    }
    show('analysis',!!s.lastBot);
    if(s.lastBot){
        const {white,step,depth,nodes,score}=s.lastBot;
        text('step',(white?'Белые: ':'Чёрные: ')+square(step.from)+(step.taken<0?' → ':' × ')+square(step.to));
        text('stats','Глубина: '+depth+' · Узлов: '+nodes.toLocaleString('ru')+'\nОценка за этот цвет: '+(score>0?'+':'')+score);
    }
    show('watch',watch&&playing);text('pause',s.paused?'Продолжить':'Пауза');$('one').disabled=!s.paused;
    const offered=s.drawOfferedByWhite!==null, mine=s.drawOfferedByWhite===s.youWhite;
    show('drawPanel',network&&playing&&(s.canOfferDraw||offered));
    show('offer',s.canOfferDraw);show('reply',offered&&!mine);
    text('drawTitle',!offered?'Можно договориться о ничьей':mine?'Ничья предложена':'Соперник предлагает ничью');
    text('drawInfo',offered?(mine?'Твой следующий ход снимет предложение.':'При согласии партия завершится.'):
        s.repetitions>=2?'Позиция встретилась второй раз.':'У обеих сторон есть дамки.');
    show('resign',playing&&!watch);show('back',s.youWhite);
    show('again',s.active&&!!s.outcome);$('again').disabled=s.ready;
}
function closed(message){
    state=null;show('menu',false);show('match',false);show('notice',true);
    text('notice',message);text('tip','Открой действующую ссылку из терминала или новое приглашение.');
}
if(!/^[a-fA-F0-9]+$/.test(key))closed('Нужна полная ссылка на партию.');
else{
    socket=new WebSocket('ws://'+location.host+'/play/'+key);
    socket.onmessage=e=>{
        state=JSON.parse(e.data);pending=false;
        selected=state.moves.length?state.forced:-1;
        render();
    };
    socket.onclose=e=>closed(e.reason||'Сеанс завершён или ссылка недействительна.');
}
